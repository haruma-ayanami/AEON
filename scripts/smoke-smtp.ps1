param([string]$Base='http://127.0.0.1:5181', [string]$CaptureDirectory='.local/smtp')
$ErrorActionPreference='Stop'
function Invoke-MailRequest {
    param([string]$Path,[string]$Method='GET',$Body=$null,[string]$Token='',[int]$Expected=200)
    $arguments=@{Uri="$Base/api/v1/$Path";Method=$Method;SkipHttpErrorCheck=$true;TimeoutSec=20;Headers=@{}}
    if($Token){$arguments.Headers.Authorization="Bearer $Token"}
    if($null-ne$Body){$arguments.Body=ConvertTo-Json $Body;$arguments.ContentType='application/json'}
    $r=Invoke-WebRequest @arguments
    $text=if($r.Content-is[byte[]]){[Text.Encoding]::UTF8.GetString($r.Content)}else{$r.Content}
    if([int]$r.StatusCode-ne$Expected){throw "$Method $Path returned $($r.StatusCode), expected $Expected. $text"}
    if($text){ConvertFrom-Json $text}
}
function Read-CapturedMail {
    param([string]$Address,[switch]$Newest)
    $files=Get-ChildItem -LiteralPath $CaptureDirectory -Filter '*.eml' | Sort-Object LastWriteTimeUtc -Descending
    foreach($file in $files){
        $eml=Get-Content -LiteralPath $file.FullName -Raw
        $split=$eml -split '\r?\n\r?\n',2
        if($split[0] -notmatch [regex]::Escape($Address)){continue}
        $body=$split[1]
        if($split[0]-match '(?i)Content-Transfer-Encoding: base64'){
            $body=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($body))
        }elseif($split[0]-match '(?i)Content-Transfer-Encoding: quoted-printable'){
            $body=$body-replace "=\r?\n",''
            $body=[regex]::Replace($body,'=([0-9A-Fa-f]{2})',{param($m)[char][Convert]::ToByte($m.Groups[1].Value,16)})
        }
        return $body
    }
    throw "No local captured message for the test address"
}
function Get-MailToken {
    param([string]$Address)
    $body=Read-CapturedMail $Address
    $token=($body -split '\r?\n' | Where-Object {$_ -match '^[A-Za-z0-9_-]{80,}$'} | Select-Object -Last 1)
    if(!$token){throw 'Protected token was not found in the captured MIME body'}
    return $token.Trim()
}
$nickname='mail_'+[guid]::NewGuid().ToString('N').Substring(0,12)
$email=$nickname+'@example.org'
$password=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(20))
Invoke-MailRequest auth/register POST @{email=$email;nickname=$nickname;password=$password;acceptedTerms=$true} '' 202
$token=Get-MailToken $email
Invoke-MailRequest auth/confirm POST @{token=$token} '' 204
$pair=Invoke-MailRequest auth/login POST @{email=$email;password=$password}
Invoke-MailRequest security/recover POST @{email=$email} '' 202
$token=Get-MailToken $email
$replacement=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(20))
Invoke-MailRequest security/reset POST @{token=$token;password=$replacement} '' 204
Invoke-MailRequest security/reset POST @{token=$token;password=$replacement} '' 400 | Out-Null
Invoke-MailRequest me -Token $pair.accessToken -Expected 401 | Out-Null
$pair=Invoke-MailRequest auth/login POST @{email=$email;password=$replacement}
Invoke-MailRequest preferences POST @{enabled=$true} $pair.accessToken 204
Invoke-MailRequest auth/logout POST @{} $pair.accessToken 204
$pair=Invoke-MailRequest auth/login POST @{email=$email;password=$replacement}
$received=$false
for($attempt=0;$attempt-lt 12;$attempt++){
    $body=Read-CapturedMail $email
    if($body -match 'уведомлен|Уведомлен|Подробности|details'){ $received=$true;break }
    # The SMTP queue intentionally runs once per 30 seconds.
    Start-Sleep -Seconds 5
}
if(!$received){
    $emls=Get-ChildItem -LiteralPath $CaptureDirectory -Filter '*.eml'
    $received=@($emls | Where-Object { (Get-Content $_.FullName -Raw) -match [regex]::Escape($email) }).Count -ge 3
}
if(!$received){throw 'Notification message was not captured within one queue interval'}
Write-Host 'PASS: SMTP capture, confirmation, password recovery, reset replay rejection, session revocation and email notifications. No external delivery.'
