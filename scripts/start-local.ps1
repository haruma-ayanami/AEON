param([switch]$SkipBuild, [switch]$NoWorkers)
$ErrorActionPreference = 'Stop'
$aeonRoot = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$aeonRootHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($aeonRoot.ToLowerInvariant())))
$aeonMutex = [Threading.Mutex]::new($false, ('Local\AEON.Launcher.' + $aeonRootHash.Substring(0,24)))
$aeonOwnsMutex = $false
$workers = @()
$workerStopFile = $null
Push-Location $aeonRoot
try {
    try { $aeonOwnsMutex = $aeonMutex.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $aeonOwnsMutex = $true }
    if (!$aeonOwnsMutex) { throw 'AEON is already running from this checkout. Stop its launcher with Ctrl+C before starting or rebuilding.' }
    # Fail before touching DLLs or starting child processes if another service owns the port.
    $aeonProbe = [Net.Sockets.TcpClient]::new()
    try {
        $aeonConnected = $aeonProbe.ConnectAsync('127.0.0.1',5180).Wait(750)
        if ($aeonConnected -and $aeonProbe.Connected) { throw 'Port 5180 is already in use. Stop the previous AEON launcher before starting or rebuilding.' }
    } catch [AggregateException] { }
    finally { $aeonProbe.Dispose() }
    if (!$SkipBuild) {
        dotnet build AEON.slnx -m:1 -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Backend build failed' }
        pnpm.cmd --dir src/web install --frozen-lockfile
        if ($LASTEXITCODE) { throw 'Web dependency installation failed' }
        pnpm.cmd --dir src/web build
        if ($LASTEXITCODE) { throw 'Web build failed' }
    }
    . (Join-Path $PSScriptRoot 'local-db.ps1')
    $env:Web__Root = Join-Path $aeonRoot 'src/web/dist'
    $env:Logging__LogLevel__Default = 'Warning'
    if (!$env:MarketData__Enabled) { $env:MarketData__Enabled = 'true' }
    $env:Ethereum__Origin = 'http://127.0.0.1:5180'
    if (!$env:Evm__RpcUrls__ETH_SEPOLIA) { $env:Evm__RpcUrls__ETH_SEPOLIA = if ($env:Ethereum__RpcUrl) { $env:Ethereum__RpcUrl } else { 'https://ethereum-sepolia-rpc.publicnode.com' } }
    if (!$env:Evm__RpcUrls__POLYGON_AMOY) { $env:Evm__RpcUrls__POLYGON_AMOY = 'https://polygon-amoy.drpc.org' }
    if (!$env:Evm__RpcUrls__BSC_TESTNET) { $env:Evm__RpcUrls__BSC_TESTNET = 'https://bsc-testnet-dataseed.bnbchain.org' }
    dotnet src/backend/AEON.Api/bin/Debug/net10.0/AEON.Api.dll --prepare-local
    if ($LASTEXITCODE) { throw 'Database preparation failed' }
    if (!$NoWorkers) {
        $workerDll = Join-Path $aeonRoot 'src/backend/AEON.Worker/bin/Debug/net10.0/AEON.Worker.dll'
        if (!(Test-Path -LiteralPath $workerDll)) { throw 'Build AEON.Worker or pass -NoWorkers' }
        $logs = Join-Path $aeonRoot '.local/worker-logs'
        [void][IO.Directory]::CreateDirectory($logs)
        $workerStopFile = Join-Path $logs ('stop-' + [guid]::NewGuid().ToString('N'))
        $previousNetwork = $env:Ethereum__NetworkCode
        $previousWorkerStop = $env:Worker__StopFile
        $previousNativeOnly = $env:NativeChains__Only
        $previousNativeEnabled = $env:NativeChains__Enabled
        try {
            $env:Worker__StopFile = $workerStopFile
            $env:NativeChains__Only = 'false'
            foreach ($code in @('ETH_SEPOLIA','POLYGON_AMOY','BSC_TESTNET')) {
                $env:Ethereum__NetworkCode = $code
                $workers += Start-Process -FilePath (Get-Command dotnet.exe).Source -ArgumentList @('"' + $workerDll + '"') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $logs "$code.out.log") -RedirectStandardError (Join-Path $logs "$code.error.log")
                if ($workers[-1].WaitForExit(300)) { throw "AEON worker $code failed to start. Inspect .local/worker-logs." }
            }
            $env:NativeChains__Only = 'true'
            $env:NativeChains__Enabled = 'true'
            $workers += Start-Process -FilePath (Get-Command dotnet.exe).Source -ArgumentList @('"' + $workerDll + '"') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $logs 'native.out.log') -RedirectStandardError (Join-Path $logs 'native.error.log')
            if ($workers[-1].WaitForExit(300)) { throw 'Native chain worker failed to start. Inspect .local/worker-logs.' }
        } finally {
            $env:Ethereum__NetworkCode = $previousNetwork
            $env:Worker__StopFile = $previousWorkerStop
            $env:NativeChains__Only = $previousNativeOnly
            $env:NativeChains__Enabled = $previousNativeEnabled
        }
    }
    Write-Host 'Starting AEON at http://127.0.0.1:5180'
    dotnet src/backend/AEON.Api/bin/Debug/net10.0/AEON.Api.dll --urls http://127.0.0.1:5180
    if ($LASTEXITCODE) { throw "AEON API exited with code $LASTEXITCODE" }
} finally {
    if ($workerStopFile) { [IO.File]::WriteAllText($workerStopFile, 'stop') }
    $aeonStopDeadline = [DateTime]::UtcNow.AddSeconds(15)
    foreach ($worker in $workers) {
        $remaining = [Math]::Max(0,[int]($aeonStopDeadline-[DateTime]::UtcNow).TotalMilliseconds)
        if (!$worker.HasExited -and !$worker.WaitForExit($remaining)) {
            Write-Warning "AEON worker $($worker.Id) exceeded the shutdown timeout; rolling back its open transaction by terminating the process."
            $worker.Kill()
            $worker.WaitForExit(5000) | Out-Null
        }
        $worker.Dispose()
    }
    if ($workerStopFile) { Remove-Item -LiteralPath $workerStopFile -ErrorAction SilentlyContinue }
    if ($aeonOwnsMutex) { $aeonMutex.ReleaseMutex() }
    $aeonMutex.Dispose()
    Pop-Location
}
