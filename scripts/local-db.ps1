# Windows, PowerShell 7. Dot-source this file to configure the current shell.
param([switch]$Stop)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'local-db.ps1 requires Windows and PowerShell 7.' }
$pgBin = Join-Path $env:ProgramFiles 'PostgreSQL\18\bin'
$dataRoot = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AEON\local'
$cluster = Join-Path $dataRoot 'pg18'
$pgCtl = Join-Path $pgBin 'pg_ctl.exe'
$secretFile = Join-Path $dataRoot 'postgres.xml'
$aeonPort = 55439
if (!(Test-Path -LiteralPath $pgCtl)) { throw 'PostgreSQL 18 is required for this Windows launcher.' }
$aeonDbMutex = [Threading.Mutex]::new($false, 'Local\AEON.PostgreSQL18.Local')
$aeonDbOwnsMutex = $false
try {
    try { $aeonDbOwnsMutex = $aeonDbMutex.WaitOne(15000) }
    catch [Threading.AbandonedMutexException] { $aeonDbOwnsMutex = $true }
    if (!$aeonDbOwnsMutex) { throw 'Another AEON database preparation is in progress. Try again after it completes.' }
if ($Stop) {
    & $pgCtl -D $cluster stop -m fast
    return
}
[void][IO.Directory]::CreateDirectory($dataRoot)
if (!(Test-Path -LiteralPath $secretFile)) {
    if (Test-Path -LiteralPath $cluster) { throw 'Missing local credentials. No changes were made to the cluster.' }
    $secret = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    [PSCredential]::new('aeon_local', (ConvertTo-SecureString $secret -AsPlainText -Force)) | Export-Clixml -LiteralPath $secretFile
}
$credential = Import-Clixml -LiteralPath $secretFile
$pgPassword = $credential.GetNetworkCredential().Password
if (!(Test-Path -LiteralPath (Join-Path $cluster 'PG_VERSION'))) {
    $pwFile = Join-Path $dataRoot ([IO.Path]::GetRandomFileName())
    try {
        [IO.File]::WriteAllText($pwFile, $pgPassword)
        & (Join-Path $pgBin 'initdb.exe') -D $cluster -U aeon_local "--pwfile=$pwFile" -A scram-sha-256 -E UTF8 --locale=C
        if ($LASTEXITCODE) { throw 'initdb failed' }
    } finally { Remove-Item -LiteralPath $pwFile -ErrorAction SilentlyContinue }
}
& $pgCtl -D $cluster status | Out-Null
if ($LASTEXITCODE) {
    & $pgCtl -D $cluster -l (Join-Path $dataRoot 'postgres.log') -o "-h 127.0.0.1 -p $aeonPort" -w start
    if ($LASTEXITCODE) { throw 'Could not start AEON PostgreSQL' }
}
$previousPassword = $env:PGPASSWORD
try {
    $env:PGPASSWORD = $pgPassword
    $exists = & (Join-Path $pgBin 'psql.exe') -X -w -U aeon_local -h 127.0.0.1 -p $aeonPort -d postgres -Atc "select 1 from pg_database where datname='aeon_local'"
    if ($LASTEXITCODE) { throw 'Could not connect to AEON PostgreSQL' }
    if ($exists -ne '1') {
        & (Join-Path $pgBin 'createdb.exe') -w -U aeon_local -h 127.0.0.1 -p $aeonPort aeon_local
        if ($LASTEXITCODE) { throw 'Could not create AEON database' }
    }
} finally { $env:PGPASSWORD = $previousPassword }
$env:ConnectionStrings__Aeon = "Host=127.0.0.1;Port=$aeonPort;Database=aeon_local;Username=aeon_local;Password=$pgPassword"
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:Demo__Enabled = 'true'
$pgPassword = $credential = $secret = $null

} finally {
    if ($aeonDbOwnsMutex) { $aeonDbMutex.ReleaseMutex() }
    $aeonDbMutex.Dispose()
}
