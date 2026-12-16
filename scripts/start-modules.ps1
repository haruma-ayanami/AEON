# Separate development database and port. Does not migrate aeon_local or replace showcase files.
param([ValidateRange(1024,65535)][int]$Port=5183)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $probe=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$Port)
    try { $probe.Start() } finally { $probe.Stop() }
    $credential=Import-Clixml -LiteralPath (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AEON/local/postgres.xml')
    $pgBin=Join-Path $env:ProgramFiles 'PostgreSQL/18/bin'
    $oldPassword=$env:PGPASSWORD
    try {
        $env:PGPASSWORD=$credential.GetNetworkCredential().Password
        $exists=& (Join-Path $pgBin 'psql.exe') -X -w -U aeon_local -h 127.0.0.1 -p 55439 -d postgres -Atc "select 1 from pg_database where datname='aeon_modules'"
        if($LASTEXITCODE){throw 'Start the local PostgreSQL server first.'}
        if($exists -ne '1'){
            & (Join-Path $pgBin 'createdb.exe') -w -U aeon_local -h 127.0.0.1 -p 55439 aeon_modules
            if($LASTEXITCODE){throw 'Could not create separate modules database.'}
        }
        $connection=[System.Data.Common.DbConnectionStringBuilder]::new()
        $connection['Host']='127.0.0.1'
        $connection['Port']=55439
        $connection['Database']='aeon_modules'
        $connection['Username']='aeon_local'
        $connection['Password']=$env:PGPASSWORD
        $env:ConnectionStrings__Aeon=$connection.ConnectionString
    } finally { $env:PGPASSWORD=$oldPassword }
    $env:ASPNETCORE_ENVIRONMENT=$env:DOTNET_ENVIRONMENT='Development'
    $env:Demo__Enabled='false'
    $env:Web__Root=Join-Path $PWD 'src/web/dist'
    $env:Passkeys__Origins__0="http://localhost:$Port"
    $env:Passkeys__RpId='localhost'
    $api=Join-Path $PWD 'src/backend/AEON.Api/bin/Release/net10.0/AEON.Api.dll'
    dotnet $api --migrate
    if($LASTEXITCODE){throw 'Modules migration failed.'}
    $env:NativeChains__Only='true'
    $env:NativeChains__Enabled='true'
    $workerDll=Join-Path $PWD 'src/backend/AEON.Worker/bin/Release/net10.0/AEON.Worker.dll'
    $worker=Start-Process -FilePath (Get-Command dotnet.exe).Source -ArgumentList @('"'+$workerDll+'"') -WindowStyle Hidden -PassThru
    try {
        if($worker.WaitForExit(500)){throw 'Native worker failed to start.'}
        Write-Host "Modules: http://localhost:$Port (separate aeon_modules database)"
        dotnet $api --urls "http://localhost:$Port"
    } finally {
        if(!$worker.HasExited){$worker.Kill();$worker.WaitForExit(5000)|Out-Null}
        $worker.Dispose()
    }
} finally { Pop-Location }
