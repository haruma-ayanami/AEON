# Read-only provider capabilities check. Uses no wallet addresses, keys or transactions.
$ErrorActionPreference='Stop'
$networks=@(
    @{Code='ETH_SEPOLIA';Chain=11155111;Url='https://ethereum-sepolia-rpc.publicnode.com'},
    @{Code='POLYGON_AMOY';Chain=80002;Url='https://polygon-amoy.drpc.org'},
    @{Code='BSC_TESTNET';Chain=97;Url='https://bsc-testnet-dataseed.bnbchain.org'}
)
function Invoke-ChainRead {
    param([string]$Url,[string]$Method,[object[]]$Params)
    $response=Invoke-RestMethod -Uri $Url -Method Post -ContentType application/json -TimeoutSec 15 -Body (ConvertTo-Json @{jsonrpc='2.0';id=1;method=$Method;params=$Params} -Depth 8)
    if($response.error -or $null -eq $response.result){throw "RPC rejected $Method"}
    return $response.result
}
$failed=0
foreach($network in $networks){
    try {
        $chain=Invoke-ChainRead $network.Url eth_chainId @()
        if([Convert]::ToInt64($chain.Substring(2),16) -ne $network.Chain){throw 'Chain ID mismatch'}
        $block=Invoke-ChainRead $network.Url eth_getBlockByNumber @('finalized',$false)
        $balance=Invoke-ChainRead $network.Url eth_getBalance @('0x0000000000000000000000000000000000000000',@{blockHash=$block.hash;requireCanonical=$true})
        if($balance -notmatch '^0x[0-9a-fA-F]+$'){throw 'Invalid balance response'}
        Write-Output "PASS $($network.Code): chain ID, finalized block and canonical block-hash balance"
    } catch {
        $failed++
        Write-Warning "$($network.Code): $($_.Exception.Message)"
    }
}
if($failed){throw "$failed public RPC checks failed. Configure a provider with finalized and EIP-1898 support."}
