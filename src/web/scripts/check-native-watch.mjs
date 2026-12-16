import assert from 'node:assert/strict'
import fs from 'node:fs/promises'
import path from 'node:path'
import {fileURLToPath} from 'node:url'
import ts from 'typescript'

const root=path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const source=await fs.readFile(path.join(root,'src/native/native.ts'),'utf8')
const js=ts.transpileModule(source,{compilerOptions:{module:ts.ModuleKind.ESNext,target:ts.ScriptTarget.ES2022}}).outputText
const {quantity,stale,explorer,receiveUri,mergeTransfers,pageSize}=await import('data:text/javascript;base64,'+Buffer.from(js).toString('base64'))
assert.equal(quantity('0.000000001'),'0.000000001')
assert.equal(quantity('0.00000001','ru'),'0,00000001')
assert.equal(quantity('21000000.00000000'),'21000000')
assert.equal(quantity('12345678901234567890.123456789'),'12345678901234567890.123456789')
assert.equal(quantity('-0.00000001'),'-0.00000001')
assert.equal(quantity(null),'—')
assert.equal(quantity('NaN'),'—')
assert.equal(quantity('1e-8'),'—')
const now=Date.now()
assert.equal(stale(null,now),true)
assert.equal(stale({updatedAt:'not-a-date'},now),true)
assert.equal(stale({updatedAt:new Date(now-300001).toISOString()},now),true)
assert.equal(stale({updatedAt:new Date(now-1000).toISOString()},now),false)
assert.equal(pageSize,25)
const first=Array.from({length:25},(_,i)=>({txHash:'tx'+i,status:'CONFIRMED'}))
const second=[{txHash:'tx24'},...Array.from({length:24},(_,i)=>({txHash:'tx'+(25+i)}))]
const merged=mergeTransfers(first,second)
assert.equal(merged.length,49)
assert.equal(new Set(merged.map(t=>t.txHash)).size,49)
assert.equal(first.length,25)
assert.equal(second.length,25)
assert.equal(explorer('SOL_DEVNET','tx','abc?x=1'),'https://explorer.solana.com/tx/abc%3Fx%3D1?cluster=devnet')
assert.equal(explorer('BTC_TESTNET','address','tb1xyz'),'https://blockstream.info/testnet/address/tb1xyz')
assert.equal(receiveUri('SOL_DEVNET','abc'),'solana:abc')
assert.equal(receiveUri('BTC_TESTNET','tb1xyz'),'bitcoin:tb1xyz')
console.log('PASS: native watch exact decimal display, signed pending delta, stale states, page deduplication, testnet explorer and QR URIs.')
