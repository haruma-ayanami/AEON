param([string]$Base = 'http://127.0.0.1:5180')
$ErrorActionPreference = 'Stop'
function Invoke-AeonRequest {
    param([string]$Path, [string]$Method = 'GET', $Body = $null, [string]$Token = '', [int]$Expected = 200)
    $headers = @{}
    if ($Token) { $headers.Authorization = "Bearer $Token" }
    $arguments = @{Uri="$Base/api/v1/$Path"; Method=$Method; Headers=$headers; SkipHttpErrorCheck=$true}
    if ($null -ne $Body) { $arguments.Body = ConvertTo-Json $Body -Depth 10; $arguments.ContentType='application/json' }
    $response = Invoke-WebRequest @arguments
    if ([int]$response.StatusCode -ne $Expected) {
        throw "$Method $Path returned $($response.StatusCode), expected $Expected. $($response.Content)"
    }
    if ($response.Content) {
        $content = if ($response.Content -is [byte[]]) { [Text.Encoding]::UTF8.GetString($response.Content) } else { $response.Content }
        if ($content) { return ConvertFrom-Json $content }
    }
}
function Assert-AeonValue {
    param([bool]$Valid, [string]$Message)
    if (!$Valid) { throw $Message }
}
$alice = (Invoke-AeonRequest auth/demo POST @{account='alice'}).accessToken
$bob = (Invoke-AeonRequest auth/demo POST @{account='bob'}).accessToken
$admin = (Invoke-AeonRequest auth/demo POST @{account='admin'}).accessToken
$aProfile = Invoke-AeonRequest me -Token $alice
$bProfile = Invoke-AeonRequest me -Token $bob
$initialAlice = (Invoke-AeonRequest funds -Token $alice).available
$initialLocked = (Invoke-AeonRequest funds -Token $alice).locked
$initialBob = (Invoke-AeonRequest funds -Token $bob).available
$draft = @{side='SELL';method='SBP';price=250000;totalAmount=0.01;minOrderFiat=100;maxOrderFiat=2000;paymentWindowMin=15;terms='Smoke revision';details='Учебные реквизиты';requestId=[guid]::NewGuid().ToString()}
$published = Invoke-AeonRequest p2p/offers POST $draft $alice
$originalId = $published.offerId
Invoke-AeonRequest "p2p/offers/$originalId" -Token $bob -Expected 404 | Out-Null
$draft.requestId = [guid]::NewGuid().ToString()
$draft.price = 260000
$replacement = Invoke-AeonRequest "p2p/offers/$originalId/replace" POST $draft $alice
$same = Invoke-AeonRequest "p2p/offers/$originalId/replace" POST $draft $alice
Assert-AeonValue ($replacement.offerId -eq $same.offerId) 'Offer revision request was duplicated'
$old = Invoke-AeonRequest "p2p/offers/$originalId" -Token $alice
Assert-AeonValue ($old.status -eq 'CLOSED' -and $old.price -eq 250000) 'Original offer terms changed'
Invoke-AeonRequest "p2p/offers/$($replacement.offerId)/status" POST @{status='CLOSED'} $alice 204
$offer = @(Invoke-AeonRequest 'p2p/offers?side=SELL' -Token $bob) | Where-Object ownerId -EQ $aProfile.userId | Select-Object -First 1
Assert-AeonValue ($null -ne $offer) 'No Alice offer'
$body = @{offerId=$offer.offerId;amount=0.01;requestId=[guid]::NewGuid().ToString()}
$deal = Invoke-AeonRequest p2p/deals POST $body $bob
$replay = Invoke-AeonRequest p2p/deals POST $body $bob
Assert-AeonValue ($deal.dealId -eq $replay.dealId) 'Repeated creation was not idempotent'
$room = Invoke-AeonRequest "p2p/deals/$($deal.dealId)" -Token $bob
Assert-AeonValue ($room.status -eq 'ESCROW_LOCKED') 'Escrow not reserved'
Invoke-AeonRequest "p2p/deals/$($deal.dealId)" -Token $admin -Expected 404 | Out-Null
Invoke-AeonRequest "p2p/deals/$($deal.dealId)/paid" POST @{} $bob 204
Invoke-AeonRequest "p2p/deals/$($deal.dealId)/release" POST @{} $alice 204
Invoke-AeonRequest "p2p/deals/$($deal.dealId)/release" POST @{} $alice 409 | Out-Null
$room = Invoke-AeonRequest "p2p/deals/$($deal.dealId)" -Token $bob
Assert-AeonValue ($room.status -eq 'COMPLETED') 'Release did not complete'
Assert-AeonValue ((Invoke-AeonRequest funds -Token $bob).available -eq $initialBob + 0.01) 'Buyer balance incorrect'
Assert-AeonValue ((Invoke-AeonRequest funds -Token $alice).available -eq $initialAlice - 0.01) 'Seller balance incorrect'
$transfer = @{nickname='alice';amount=0.01;requestId=[guid]::NewGuid().ToString()}
Invoke-AeonRequest funds/transfer POST $transfer $bob 204
Invoke-AeonRequest funds/transfer POST $transfer $bob 204
Assert-AeonValue ((Invoke-AeonRequest funds -Token $bob).available -eq $initialBob) 'Duplicate transfer affected balance'
Invoke-AeonRequest admin/users -Token $bob -Expected 403 | Out-Null
$body.requestId = [guid]::NewGuid().ToString()
$disputed = Invoke-AeonRequest p2p/deals POST $body $bob
Invoke-AeonRequest "p2p/deals/$($disputed.dealId)/dispute" POST @{description='Проверка арбитража на учебных данных'} $bob 204
Invoke-AeonRequest "p2p/deals/$($disputed.dealId)/resolve" POST @{resolution='REFUND_TO_SELLER';comment='Учебная проверка возврата'} $admin 204
$funds = Invoke-AeonRequest funds -Token $alice
Assert-AeonValue ($funds.available -eq $initialAlice -and $funds.locked -eq $initialLocked) 'Escrow refund incorrect'
Invoke-AeonRequest 'funds/whitelist' POST @{address='0x0000000000000000000000000000000000000001';label='Smoke-local'} $alice 204
$destination = @(Invoke-AeonRequest funds/whitelist -Token $alice) | Where-Object label -EQ 'Smoke-local' | Select-Object -First 1
Invoke-AeonRequest funds/withdrawals POST @{whitelistId=$destination.id;amount=0.01;requestId=[guid]::NewGuid().ToString()} $alice 204
$withdrawal = @(Invoke-AeonRequest funds/withdrawals -Token $alice) | Where-Object status -EQ PENDING | Select-Object -First 1
Invoke-AeonRequest "admin/withdrawals/$($withdrawal.withdrawalId)" POST @{approve=$false;reason='Учебная проверка возврата'} $admin 204
Invoke-AeonRequest "funds/whitelist/$($destination.id)" DELETE $null $alice 204
$depositBody = @{amount=0.01;requestId=[guid]::NewGuid().ToString()}
Invoke-AeonRequest funds/deposits POST $depositBody $bob 204
Invoke-AeonRequest funds/deposits POST $depositBody $bob 204
$deposit = @(Invoke-AeonRequest funds/deposits -Token $bob) | Where-Object status -EQ PENDING | Select-Object -First 1
Invoke-AeonRequest "admin/deposits/$($deposit.depositId)" POST @{approve=$true} $admin 204
Invoke-AeonRequest "admin/deposits/$($deposit.depositId)" POST @{approve=$true} $admin 409 | Out-Null
Invoke-AeonRequest funds/whitelist POST @{address='0x0000000000000000000000000000000000000001';label='Smoke-local'} $bob 204
$destination = @(Invoke-AeonRequest funds/whitelist -Token $bob) | Where-Object label -EQ 'Smoke-local' | Select-Object -First 1
Invoke-AeonRequest funds/withdrawals POST @{whitelistId=$destination.id;amount=0.01;requestId=[guid]::NewGuid().ToString()} $bob 204
$withdrawal = @(Invoke-AeonRequest funds/withdrawals -Token $bob) | Where-Object status -EQ PENDING | Select-Object -First 1
Invoke-AeonRequest "admin/withdrawals/$($withdrawal.withdrawalId)" POST @{approve=$true} $admin 204
Invoke-AeonRequest "admin/withdrawals/$($withdrawal.withdrawalId)" POST @{approve=$true} $admin 409 | Out-Null
Invoke-AeonRequest "funds/whitelist/$($destination.id)" DELETE $null $bob 204
Assert-AeonValue ((Invoke-AeonRequest funds -Token $bob).available -eq $initialBob) 'Deposit/withdrawal settlement mismatch'
$report = Invoke-AeonRequest admin/system -Token $admin
Assert-AeonValue ($report.mismatches -eq 0 -and $report.net -eq 0) 'Ledger is not balanced'
Invoke-AeonRequest analytics -Token $alice | Out-Null
Invoke-AeonRequest security/sessions -Token $alice | Out-Null
Invoke-AeonRequest notifications -Token $alice | Out-Null
Invoke-AeonRequest preferences -Token $alice | Out-Null
$response = Invoke-WebRequest "$Base/"
Assert-AeonValue ($response.Content -match 'id="app"') 'SPA was not served'
$ready = Invoke-WebRequest "$Base/health/ready"
Assert-AeonValue ($ready.StatusCode -eq 200) 'Readiness failed'
Write-Host 'PASS: API, SPA, auth, role boundaries, P2P release, replay protection, arbitration, withdrawal refund and balanced ledger.'
