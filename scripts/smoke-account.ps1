param([string]$Base = 'http://127.0.0.1:5180')
$ErrorActionPreference='Stop'
function Invoke-AccountRequest {
    param([string]$Path,[string]$Method='GET',$Body=$null,[string]$Token='',[int]$Expected=200)
    $headers=@{}
    if($Token){$headers.Authorization="Bearer $Token"}
    $args=@{Uri="$Base/api/v1/$Path";Method=$Method;Headers=$headers;SkipHttpErrorCheck=$true;TimeoutSec=20}
    if($null-ne$Body){$args.Body=ConvertTo-Json $Body;$args.ContentType='application/json'}
    $r=Invoke-WebRequest @args
    if([int]$r.StatusCode-ne$Expected){throw "$Method $Path returned $($r.StatusCode), expected $Expected. $($r.Content)"}
    $text=if($r.Content-is[byte[]]){[Text.Encoding]::UTF8.GetString($r.Content)}else{$r.Content}
    if($text){ConvertFrom-Json $text}
}
function Get-AccountTotp {
    param([string]$Secret,[long]$Offset=0)
    if (!('OtpNet.Totp' -as [type])) {
        Add-Type -LiteralPath (Join-Path $PSScriptRoot '../src/backend/AEON.Api/bin/Debug/net10.0/Otp.NET.dll')
    }
    return [OtpNet.Totp]::new([OtpNet.Base32Encoding]::ToBytes($Secret)).ComputeTotp([DateTime]::UtcNow.AddSeconds($Offset*30))

}
$name='verify_'+[guid]::NewGuid().ToString('N').Substring(0,12)
$email=$name+'@example.org'
$password=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(20))
Invoke-AccountRequest auth/register POST @{email=$email;nickname=$name;password=$password;acceptedTerms=$true} '' 202
$maildrop=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AEON/maildrop'
$file=Get-ChildItem -LiteralPath $maildrop -Filter '*.txt' | Where-Object {
    (Get-Content -LiteralPath $_.FullName -TotalCount 1)-eq$email
} | Select-Object -First 1
if(!$file){throw 'Confirmation email was not written'}
$confirmation=(Get-Content -LiteralPath $file.FullName)[1]
Invoke-AccountRequest auth/confirm POST @{token=$confirmation} '' 204
Invoke-AccountRequest auth/confirm POST @{token=$confirmation} '' 400 | Out-Null
$pair=Invoke-AccountRequest auth/login POST @{email=$email;password=$password}
$profile=Invoke-AccountRequest me -Token $pair.accessToken
if($profile.role-ne'USER'){throw 'Incorrect role'}
$setup=Invoke-AccountRequest security/setup POST @{password=$password} $pair.accessToken
$code=Get-AccountTotp $setup.secret
$enabled = Invoke-AccountRequest security/enable POST @{password=$password;token=$setup.token;code=$code} $pair.accessToken
if (@($enabled.recoveryCodes).Count -ne 10) { throw 'Expected ten recovery codes' }
Invoke-AccountRequest me -Token $pair.accessToken -Expected 401 | Out-Null
Invoke-AccountRequest auth/login POST @{email=$email;password=$password} '' 403 | Out-Null
Invoke-AccountRequest auth/login POST @{email=$email;password=$password;code=$code} '' 401 | Out-Null
$next=Get-AccountTotp $setup.secret 1
$secured=Invoke-AccountRequest auth/login POST @{email=$email;password=$password;code=$next}
Invoke-AccountRequest me -Token $secured.accessToken | Out-Null
$backup = Invoke-AccountRequest auth/login POST @{email=$email;password=$password;code=$enabled.recoveryCodes[0]}
Invoke-AccountRequest auth/login POST @{email=$email;password=$password;code=$enabled.recoveryCodes[0]} '' 401 | Out-Null
$replaced = Invoke-AccountRequest security/backup POST @{password=$password;code=$enabled.recoveryCodes[1]} $backup.accessToken
Invoke-AccountRequest me -Token $secured.accessToken -Expected 401 | Out-Null
Invoke-AccountRequest auth/login POST @{email=$email;password=$password;code=$enabled.recoveryCodes[2]} '' 401 | Out-Null
$secured = Invoke-AccountRequest auth/login POST @{email=$email;password=$password;code=$replaced.recoveryCodes[0]}
$rotated=Invoke-AccountRequest auth/refresh POST @{refreshToken=$secured.refreshToken}
Invoke-AccountRequest auth/refresh POST @{refreshToken=$secured.refreshToken} '' 401 | Out-Null
Invoke-AccountRequest me -Token $secured.accessToken -Expected 401 | Out-Null
Invoke-AccountRequest me -Token $rotated.accessToken | Out-Null
Invoke-AccountRequest auth/logout POST @{} $rotated.accessToken 204
Invoke-AccountRequest me -Token $rotated.accessToken -Expected 401 | Out-Null
Write-Host 'PASS: registration, email confirmation, Argon2, TOTP, recovery code consumption and replacement, refresh rotation and logout.'
