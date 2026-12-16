param([ValidateRange(1024,65535)][int]$Port=5182)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $snapshot=Join-Path (Get-Location) '.local/showcase'
    $api=Join-Path $snapshot 'api/AEON.Api.dll'
    if (!(Test-Path -LiteralPath $api)) { throw 'Showcase snapshot is missing.' }
    if (!(Test-Path -LiteralPath (Join-Path $snapshot 'web/index.html'))) { throw 'Showcase web build is missing.' }
    $probe=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$Port)
    try { $probe.Start() }
    catch {
        $socketError=$_.Exception.GetBaseException()
        if ($socketError -is [Net.Sockets.SocketException] -and $socketError.SocketErrorCode -eq [Net.Sockets.SocketError]::AddressAlreadyInUse) {
            throw "Port $Port is already in use. If AEON is running, open http://127.0.0.1:$Port . Otherwise choose another port with -Port."
        }
        throw
    }
    finally { $probe.Stop() }
    . (Join-Path $PSScriptRoot 'local-db.ps1')
    $env:Web__Root=Join-Path $snapshot 'web'
    $env:Logging__LogLevel__Default='Warning'
    $env:MarketData__Enabled='true'
    $env:Ethereum__Origin="http://127.0.0.1:$Port"
    Write-Host "AEON showcase: http://127.0.0.1:$Port"
    dotnet $api --urls "http://127.0.0.1:$Port"
    if ($LASTEXITCODE) { throw 'Showcase API stopped with an error.' }
} finally { Pop-Location }
