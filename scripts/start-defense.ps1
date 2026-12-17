param(
    [ValidateRange(1024,65535)][int]$Port=5183,
    [switch]$SkipBuild,
    [switch]$NoWorkers,
    [switch]$PrepareOnly,
    [ValidateRange(0,3600)][int]$StopAfterSeconds=0
)
$ErrorActionPreference='Stop'
if(!$IsWindows){throw 'Use PowerShell 7 on Windows.'}
$root=Split-Path $PSScriptRoot -Parent
$children=@()
$marker=$null
$mutex=[Threading.Mutex]::new($false,"Local\AEON.Defense.$Port")
$owned=$false
Push-Location $root
try {
    try{$owned=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$owned=$true}
    if(!$owned){throw "AEON is already running on port $Port. Open http://localhost:$Port"}
    $probe=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$Port)
    try{$probe.Start()}catch{throw "Port $Port is unavailable. Close its previous launcher or use -Port 5184."}finally{$probe.Stop()}
    foreach($command in @('dotnet.exe','pnpm.cmd')){if(!(Get-Command $command -ErrorAction SilentlyContinue)){throw "Install $command before starting AEON."}}
    $output=Join-Path $root '.local/defense'
    $logs=Join-Path $output 'logs'
    [void][IO.Directory]::CreateDirectory($logs)
    $api=Join-Path $output 'api/AEON.Api.dll'
    $worker=Join-Path $output 'worker/AEON.Worker.dll'
    if(!$SkipBuild){
        Write-Host '[1/5] Building current backend and web...'
        dotnet publish src/backend/AEON.Api -c Release -o (Join-Path $output 'api') -p:UseSharedCompilation=false --nologo
        if($LASTEXITCODE){throw 'API build failed.'}
        dotnet publish src/backend/AEON.Worker -c Release -o (Join-Path $output 'worker') -p:UseSharedCompilation=false --nologo
        if($LASTEXITCODE){throw 'Worker build failed.'}
        pnpm.cmd --dir src/web install --frozen-lockfile
        if($LASTEXITCODE){throw 'Could not install web dependencies.'}
        $env:VITE_NATIVE_CHAINS_ENABLED='true'
        pnpm.cmd --dir src/web build
        if($LASTEXITCODE){throw 'Web build failed.'}
        [void][IO.Directory]::CreateDirectory((Join-Path $output 'web'))
        Copy-Item src/web/dist/* -Destination (Join-Path $output 'web') -Recurse -Force
    }
    foreach($file in @($api,$worker,(Join-Path $output 'web/index.html'))){if(!(Test-Path -LiteralPath $file)){throw 'Build missing. Run without -SkipBuild.'}}
    Write-Host '[2/5] Starting local PostgreSQL...'
    . (Join-Path $PSScriptRoot 'local-db.ps1')
    $credential=Import-Clixml -LiteralPath (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AEON/local/postgres.xml')
    $oldPassword=$env:PGPASSWORD
    try{
        $env:PGPASSWORD=$credential.GetNetworkCredential().Password
        $pgBin=Join-Path $env:ProgramFiles 'PostgreSQL/18/bin'
        $exists=& (Join-Path $pgBin 'psql.exe') -X -w -U aeon_local -h 127.0.0.1 -p 55439 -d postgres -Atc "select 1 from pg_database where datname='aeon_modules'"
        if($LASTEXITCODE){throw 'PostgreSQL connection failed.'}
        if($exists -ne '1'){
            & (Join-Path $pgBin 'createdb.exe') -w -U aeon_local -h 127.0.0.1 -p 55439 aeon_modules
            if($LASTEXITCODE){throw 'Could not create aeon_modules database.'}
        }
        $connection=[System.Data.Common.DbConnectionStringBuilder]::new()
        $connection['Host']='127.0.0.1';$connection['Port']=55439;$connection['Database']='aeon_modules'
        $connection['Username']='aeon_local';$connection['Password']=$env:PGPASSWORD
        $env:ConnectionStrings__Aeon=$connection.ConnectionString
    }finally{$env:PGPASSWORD=$oldPassword}
    $env:Demo__Enabled='false'
    $env:Logging__LogLevel__Default='Warning'
    $env:Web__Root=Join-Path $output 'web'
    $env:Passkeys__Origins__0="http://localhost:$Port"
    $env:Passkeys__RpId='localhost'
    $env:Ethereum__Origin="http://localhost:$Port"
    $env:MarketData__Enabled='true'
    Write-Host '[3/5] Migrating only aeon_modules...'
    dotnet $api --migrate
    if($LASTEXITCODE){throw 'Modules migration failed. See the error above.'}
    if($PrepareOnly){Write-Host 'Preparation complete. Run ./scripts/start-defense.ps1 -SkipBuild';return}
    function Start-DefenseChild([string]$Name,[string[]]$Arguments){
        $child=Start-Process -FilePath (Get-Command dotnet.exe).Source -ArgumentList $Arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $logs "$Name.out.log") -RedirectStandardError (Join-Path $logs "$Name.error.log")
        return $child
    }
    Write-Host '[4/5] Starting API and serving built Vue web...'
    $children+=Start-DefenseChild 'api' @('"'+$api+'"','--urls',"http://localhost:$Port")
    $ready=$false
    for($attempt=0;$attempt -lt 30;$attempt++){
        if($children[0].HasExited){throw "API stopped. Inspect $logs"}
        try{$response=Invoke-WebRequest "http://localhost:$Port/health/ready" -TimeoutSec 2 -NoProxy;if($response.StatusCode -eq 200){$ready=$true;break}}catch{}
        Start-Sleep -Milliseconds 500
    }
    if(!$ready){throw "API did not become ready. Inspect $logs"}
    if(!$NoWorkers){
        Write-Host '[5/5] Starting chain workers...'
        $marker=Join-Path $logs ('stop-'+[Guid]::NewGuid().ToString('N'))
        $env:Worker__StopFile=$marker
        $env:NativeChains__Only='false'
        $urls=@{ETH_SEPOLIA='https://ethereum-sepolia-rpc.publicnode.com';POLYGON_AMOY='https://polygon-amoy.drpc.org';BSC_TESTNET='https://bsc-testnet-dataseed.bnbchain.org'}
        foreach($code in $urls.Keys){
            $env:Ethereum__NetworkCode=$code
            $setting="Evm__RpcUrls__$code"
            if(![Environment]::GetEnvironmentVariable($setting)){[Environment]::SetEnvironmentVariable($setting,$urls[$code])}
            $children+=Start-DefenseChild $code @('"'+$worker+'"')
        }
        $env:NativeChains__Only='true';$env:NativeChains__Enabled='true'
        $children+=Start-DefenseChild 'native' @('"'+$worker+'"')
    }
    Write-Host "READY: http://localhost:$Port | database aeon_modules | Ctrl+C to stop"
    Write-Host "Logs: $logs"
    $started=Get-Date
    while($true){
        foreach($child in $children){if($child.HasExited){throw "Process $($child.Id) stopped. Inspect $logs"}}
        if($StopAfterSeconds -gt 0 -and ((Get-Date)-$started).TotalSeconds -ge $StopAfterSeconds){break}
        Start-Sleep -Milliseconds 500
    }
}finally{
    if($marker){[IO.File]::WriteAllText($marker,'stop')}
    foreach($child in $children){
        if(!$child.HasExited -and !$child.WaitForExit(2000)){$child.Kill();$child.WaitForExit(5000)|Out-Null}
        $child.Dispose()
    }
    if($owned){$mutex.ReleaseMutex()}
    $mutex.Dispose()
    Pop-Location
}
