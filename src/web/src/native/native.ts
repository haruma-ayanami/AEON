export type NativeCode = 'SOL_DEVNET'|'BTC_TESTNET'
export interface NativeBalance { confirmed:string; pending:string; updatedAt:string; blockNumber?:number }
export interface NativeAddress {
  addressId:string;address:string;label:string;watchOnly:true;createdAt:string
  balance:NativeBalance|null;error?:string|null;historyLimited:boolean
}
export interface NativeTransfer {
  txHash:string;direction:'IN'|'OUT'|'SELF';amount:string
  status:'CONFIRMED'|'PENDING'|'FAILED';createdAt:string|null;blockNumber?:number;netChange:true
}
export interface NativeAsset {assetId:number;networkId:number;network:NativeCode;networkName?:string;symbol:string;decimals:number}
export interface WatchWallet {walletId:string;networkId:number;label:string;status:string}
export const pageSize=25
export function quantity(value:string|null|undefined,locale:'ru'|'en'='en'){
  if(value==null)return '—'
  if(!/^-?\d+(\.\d+)?$/.test(value))return '—'
  const [whole,fraction='']=value.split('.')
  const compact=fraction.replace(/0+$/,'')
  return whole+(compact?(locale==='ru'?',':'.')+compact:'')
}
export function stale(balance:NativeBalance|null,now=Date.now()){
  if(!balance||!Number.isFinite(Date.parse(balance.updatedAt)))return true
  return now-Date.parse(balance.updatedAt)>300000
}
export function explorer(code:NativeCode,kind:'address'|'tx',value:string){
  return code==='SOL_DEVNET'
    ? 'https://explorer.solana.com/'+(kind==='address'?'address/':'tx/')+encodeURIComponent(value)+'?cluster=devnet'
    : 'https://blockstream.info/testnet/'+(kind==='address'?'address/':'tx/')+encodeURIComponent(value)
}
export function receiveUri(code:NativeCode,address:string){
  return (code==='SOL_DEVNET'?'solana:':'bitcoin:')+address
}
export function mergeTransfers(previous:NativeTransfer[],next:NativeTransfer[]){
  const seen=new Set(previous.map(t=>t.txHash))
  return [...previous,...next.filter(t=>{if(seen.has(t.txHash))return false;seen.add(t.txHash);return true})]
}
