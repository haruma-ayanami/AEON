import assert from 'node:assert/strict'
import {readFile} from 'node:fs/promises'
import ts from 'typescript'

// Compile the production helper with only its UI API dependency replaced.
// The provider below is in-memory and cannot submit a network transaction.
let source=await readFile(new URL('../src/ethereum.ts',import.meta.url),'utf8')
source=source.replace("from 'viem'", "from '"+import.meta.resolve('viem')+"'")
source=source.replace("import { notify, post } from './api'", "const notify=()=>{}; const post=()=>{throw new Error('Unexpected API request')};")
const messages=JSON.parse(await readFile(new URL('../src/locales/en.json',import.meta.url),'utf8'))
source=source.replace("import { t } from './i18n'", 'const messages='+JSON.stringify(messages)+'; const t=(key,values={})=>(messages[key]??key).replace(/\\{(\\w+)\\}/g,(_,name)=>String(values[name]??name));')
const javascript=ts.transpileModule(source,{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.ESNext}}).outputText
const eth=await import('data:text/javascript;base64,'+Buffer.from(javascript).toString('base64'))
for(let decimals=0;decimals<=18;decimals++){
  const amounts=['0','1','99999999999999999999',decimals?'0.'+'0'.repeat(decimals-1)+'1':'7']
  for(const amount of amounts)
    assert.equal(eth.formatUnits(eth.parseUnits(amount,decimals),decimals),amount)
}
assert.throws(()=>eth.parseUnits('0.0000001',6),/decimal places/)
assert.throws(()=>eth.parseUnits('1.1',0),/decimal places/)
for(const amount of ['-1','1e18','Infinity','NaN','1.2.3',' 1','0x12'])
  assert.throws(()=>eth.parseUnits(amount))
const from='0x0000000000000000000000000000000000000001'
const recipient='0x0000000000000000000000000000000000000002'
const contract='0x0000000000000000000000000000000000000003'
const asset={...eth.nativeAsset,assetId:2,symbol:'TEST',name:'Unit Test Token',assetType:'ERC20',decimals:6,contractAddress:contract}
let etherBalance=10n**18n,tokenBalance=2000000n,activeAccount=from,activeChain='0xaa36a7',missingNetwork=false,calls=[]
globalThis.window={ethereum:{request:async({method,params})=>{
  calls.push({method,params})
  if(method==='eth_requestAccounts'||method==='eth_accounts')return [activeAccount]
  if(method==='eth_chainId')return activeChain
  if(method==='wallet_switchEthereumChain'){
    if(missingNetwork)throw Object.assign(new Error('Missing network'),{code:4902})
    throw new Error('Wrong network')
  }
  if(method==='eth_estimateGas')return '0x10000'
  if(method==='eth_gasPrice')return '0x3b9aca00'
  if(method==='eth_getBalance')return '0x'+etherBalance.toString(16)
  if(method==='eth_call')return '0x'+tokenBalance.toString(16).padStart(64,'0')
  if(method==='eth_sendTransaction')return '0x'+'a'.repeat(64)
  throw new Error('Unexpected method '+method)
}}}
const preview=await eth.previewTransfer(from,recipient,'1.234567',asset)
assert.equal(preview.recipient,recipient)
assert.equal(preview.symbol,'TEST')
assert.equal(preview.amount,'1.234567')
assert.equal(preview.tx.to,contract)
assert.equal(preview.tx.value,'0x0')
assert.equal(preview.tx.data,'0xa9059cbb'+recipient.slice(2).padStart(64,'0')+1234567n.toString(16).padStart(64,'0'))
assert.equal(preview.fee,'0.000065536')
assert.equal(calls.find(c=>c.method==='eth_call').params[0].data,'0x70a08231'+from.slice(2).padStart(64,'0'))
assert.ok(!calls.some(c=>c.method==='eth_sendTransaction'))
tokenBalance=1n
await assert.rejects(eth.previewTransfer(from,recipient,'1',asset),/token balance/)
tokenBalance=2000000n;etherBalance=0n
await assert.rejects(eth.previewTransfer(from,recipient,'1',asset),/ETH/)
etherBalance=10n**18n;activeAccount=recipient
await assert.rejects(eth.sendTransfer(preview.tx),/sender/)
activeAccount=from;activeChain='0x1'
await assert.rejects(eth.sendTransfer(preview.tx),/selected test network/)
activeChain='0xaa36a7'
assert.equal(await eth.sendTransfer(preview.tx),'0x'+'a'.repeat(64))
const native=await eth.previewTransfer(from,recipient,'0.1')
assert.equal(native.tx.to,recipient)
assert.equal(native.tx.value,'0x16345785d8a0000')
assert.equal(native.amount,'0.1')
for(const [network,chainId,symbol,networkName,explorerTxUrl] of [
  ['POLYGON_AMOY',80002,'POL','Polygon Amoy','https://amoy.polygonscan.com/tx/{hash}'],
  ['BSC_TESTNET',97,'BNB','BSC Testnet','https://testnet.bscscan.com/tx/{hash}']
]){
  const asset={...eth.nativeAsset,network,chainId,symbol,nativeSymbol:symbol,networkName,explorerTxUrl,networkId:chainId,assetId:chainId}
  activeChain='0x'+chainId.toString(16)
  const preview=await eth.previewTransfer(from,recipient,'0.1',asset)
  assert.equal(preview.tx.chainId,activeChain)
  assert.equal(preview.feeSymbol,symbol)
  assert.equal(preview.tx.to,recipient)
  const erc20={...asset,assetId:chainId+1,assetType:'ERC20',contractAddress:contract,decimals:6,symbol:'TEST'}
  const token=await eth.previewTransfer(from,recipient,'1.1',erc20)
  assert.equal(token.tx.chainId,activeChain)
  assert.equal(token.tx.to,contract)
  assert.equal(token.feeSymbol,symbol)
  assert.equal(token.symbol,'TEST')
  assert.ok(eth.explorerLink(asset,'0x'+'a'.repeat(64)).startsWith(explorerTxUrl.split('{hash}')[0]))
}
activeChain='0x1';missingNetwork=true
await assert.rejects(eth.previewTransfer(from,recipient,'0.1'),/manually/)
assert.ok(!calls.some(c=>c.method==='wallet_addEthereumChain'))
await assert.rejects(eth.sendTransfer({...native.tx,chainId:'0x1'}),/Unsupported/)
assert.equal(eth.explorerLink({...eth.nativeAsset,explorerTxUrl:'javascript:alert(1)'},'0x'+'a'.repeat(64)),undefined)
console.log('PASS: exact units 0–18 decimals, ERC-20 calldata, balances/fees, Sepolia/Amoy/BSC chain IDs, network/account changes, safe explorer links and mock submission.')
