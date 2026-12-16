import { keccak_256 } from '@noble/hashes/sha3.js'
import { bytesToHex } from '@noble/hashes/utils.js'
import { notify, post, t } from './api'

export interface WalletInfo { walletId: string; label: string; networkId: number; status: string }
export interface AssetInfo {
  assetId:number; networkId:number; network:string; symbol:string; name:string; decimals:number
  isTestnet:boolean; assetType:'NATIVE'|'ERC20'; contractAddress:string|null
  networkName:string; chainId:number|null; nativeSymbol:string; explorerTxUrl:string|null
}
export interface AssetBalance {
  assetId:number; symbol:string; amount:string|null; updatedAt:string|null; blockNumber:number|null; firstBlock:number|null
}
export const nativeAsset:AssetInfo = {assetId:1,networkId:1,network:'ETH_SEPOLIA',symbol:'ETH',name:'Ether',decimals:18,isTestnet:true,assetType:'NATIVE',contractAddress:null,networkName:'Ethereum Sepolia',chainId:11155111,nativeSymbol:'ETH',explorerTxUrl:'https://sepolia.etherscan.io/tx/{hash}'}
export interface AddressInfo {
  addressId: string
  address: string
  balance: { amount: string; updatedAt: string; blockNumber: number; firstBlock: number } | null
  balances?:AssetBalance[]
}
export interface Transfer {
  txHash: string
  blockTime: string
  blockNumber: number
  direction: 'IN' | 'OUT' | 'SELF'
  from: string
  to: string
  amount: string
  assetId:number
  position:number
  symbol?:string
  networkId?:number
}
interface Provider { request<T>(request: { method: string; params?: unknown[] }): Promise<T> }
export const supportedNetworks:Record<string,number>={ETH_SEPOLIA:11155111,POLYGON_AMOY:80002,BSC_TESTNET:97}
export function networkChain(asset:AssetInfo){
  if(!asset.isTestnet || asset.chainId!==supportedNetworks[asset.network])
    throw new Error(t('Тестовая сеть не поддерживается.','Unsupported test network.'))
  return '0x'+asset.chainId.toString(16)
}
export function explorerLink(asset:AssetInfo|undefined,hash:string){
  if(!asset?.explorerTxUrl || !/^0x[0-9a-fA-F]{64}$/.test(hash))return undefined
  try{
    const url=new URL(asset.explorerTxUrl.replace('{hash}',hash))
    return url.protocol==='https:' && !url.username && !url.password ? url.href : undefined
  }catch{return undefined}
}
export const shorten = (address: string) => address.slice(0, 7) + '…' + address.slice(-5)

export function parseUnits(value: string, decimals=18) {
  if (!Number.isInteger(decimals) || decimals<0 || decimals>18 ||
      !/^\d{1,20}([.,]\d{1,18})?$/.test(value)) throw new Error(t('Проверьте сумму актива.', 'Check the asset amount.'))
  const [whole, fraction = ''] = value.split(/[.,]/)
  if(fraction.length>decimals)throw new Error(t('Слишком много знаков после запятой. Допустимо ','Too many decimal places. Allowed: ')+decimals)
  return BigInt(whole) * 10n**BigInt(decimals) + BigInt(fraction.padEnd(decimals, '0')||'0')
}
export function formatUnits(units: bigint, precision=18) {
  const scale=10n**BigInt(precision)
  const decimals = precision ? (units % scale).toString().padStart(precision, '0').replace(/0+$/, '') : ''
  return (units / scale).toString() + (decimals ? '.' + decimals : '')
}
export const toWei=(value:string)=>parseUnits(value)
export const ether=(value:bigint)=>formatUnits(value)
export function assetBalance(address:AddressInfo,assetId:number,nativeId=1,nativeSymbol='ETH'):AssetBalance|undefined {
  return address.balances?.find(b=>b.assetId===assetId) ??
    (assetId===nativeId && address.balance ? {...address.balance,assetId:nativeId,symbol:nativeSymbol} : undefined)
}

export function checkedAddress(value: string) {
  const hex = value.slice(2)
  if (!/^0x[0-9a-f]{40}$/i.test(value) || /^0+$/.test(hex)) {
    throw new Error(t('Укажите действительный адрес Ethereum.', 'Enter a valid Ethereum address.'))
  }
  const lower = hex.toLowerCase()
  const hash = bytesToHex(keccak_256(new TextEncoder().encode(lower)))
  const checksum = Array.from(lower, (digit, i) => parseInt(hash[i], 16) >= 8 ? digit.toUpperCase() : digit).join('')
  if (hex !== lower && hex !== hex.toUpperCase() && hex !== checksum) {
    throw new Error(t('Не совпадает контрольная сумма адреса.', 'The address checksum does not match.'))
  }
  return '0x' + checksum
}

async function connection(expected?: string, switchNetwork = true, chainId=networkChain(nativeAsset)) {
  const provider = (window as Window & { ethereum?: Provider }).ethereum
  if (!provider) throw new Error(t('Откройте AEON в браузере с расширением Ethereum, например MetaMask.', 'Open AEON in a browser with an Ethereum extension such as MetaMask.'))
  if (switchNetwork) {
    await provider.request({ method: 'eth_requestAccounts' })
    if (await provider.request<string>({ method: 'eth_chainId' }) !== chainId){
      try {await provider.request({ method: 'wallet_switchEthereumChain', params: [{ chainId }] })}
      catch(error){
        if((error as {code?:number})?.code===4902)
          throw new Error(t('Добавьте выбранную тестовую сеть вручную в настройках расширения, используя данные её официальной документации.','Add the selected test network manually in your extension using its official documentation.'))
        throw error
      }
    }
  }
  const [current] = await provider.request<string[]>({ method: 'eth_accounts' })
  if (!current || (expected && current.toLowerCase() !== expected.toLowerCase())) {
    throw new Error(t('Выберите в расширении адрес отправителя.', 'Select the sender address in your extension.'))
  }
  if (await provider.request<string>({ method:'eth_chainId' }) !== chainId)
    throw new Error(t('Переключите кошелёк на выбранную тестовую сеть.', 'Switch your wallet to the selected test network.'))
  return { provider, address: checkedAddress(current) }
}

export async function linkAddress(walletId: string,network:AssetInfo=nativeAsset) {
  const { provider, address } = await connection(undefined,true,networkChain(network))
  const path = '/wallets/' + walletId + '/addresses'
  const challenge = await post<{ message: string; token: string }>(path + '/challenge', { address })
  const hex = '0x' + bytesToHex(new TextEncoder().encode(challenge.message))
  const signature = await provider.request<string>({ method: 'personal_sign', params: [hex, address] })
  return post<AddressInfo>(path, { signature, token: challenge.token })
}

export async function previewTransfer(sender: string, recipient: string, amount: string, asset:AssetInfo=nativeAsset) {
  const to = checkedAddress(recipient.trim())
  if (to === sender) throw new Error(t('Выберите другой адрес получателя.', 'Choose a different recipient address.'))
  const wei = parseUnits(amount,asset.decimals)
  if (wei === 0n) throw new Error(t('Введите сумму больше нуля.', 'Enter a positive amount.'))
  const chainId=networkChain(asset)
  const { provider } = await connection(sender,true,chainId)
  const token=asset.assetType==='ERC20'
  if(token&&!asset.contractAddress)
    throw new Error(t('У актива не указан контракт.','Missing token contract.'))
  const tx = token
    ? {from:sender,to:checkedAddress(asset.contractAddress!),value:'0x0',chainId,
        data:'0xa9059cbb'+to.slice(2).toLowerCase().padStart(64,'0')+wei.toString(16).padStart(64,'0')}
    : { from: sender, to, value: '0x' + wei.toString(16), chainId, data:'0x' }
  const [gas, price, balance] = await Promise.all([
    provider.request<string>({ method: 'eth_estimateGas', params: [tx] }),
    provider.request<string>({ method: 'eth_gasPrice' }),
    provider.request<string>({ method: 'eth_getBalance', params: [sender, 'pending'] }),
  ])
  const fee = BigInt(gas) * BigInt(price)
  if ((token?0n:wei) + fee > BigInt(balance)) throw new Error(t('Недостаточно монеты сети с учётом комиссии.','Insufficient native balance including fees.')+' '+asset.nativeSymbol)
  if(token) {
    const raw=await provider.request<string>({method:'eth_call',params:[{to:tx.to,data:'0x70a08231'+sender.slice(2).toLowerCase().padStart(64,'0')},'pending']})
    if(!/^0x[0-9a-fA-F]{64}$/.test(raw))throw new Error(t('Не удалось прочитать баланс токена.','Unable to read the token balance.'))
    if(wei>BigInt(raw))throw new Error(t('Недостаточно токенов.','Insufficient token balance.'))
  }
  return { tx, recipient:to, amount: formatUnits(wei,asset.decimals), symbol:asset.symbol, fee: ether(fee),feeSymbol:asset.nativeSymbol }
}

export async function sendTransfer(tx: Awaited<ReturnType<typeof previewTransfer>>['tx']) {
  if(!Object.values(supportedNetworks).some(id=>'0x'+id.toString(16)===tx.chainId))
    throw new Error(t('Тестовая сеть не поддерживается.','Unsupported test network.'))
  const { provider } = await connection(tx.from, false,tx.chainId)
  const hash = await provider.request<string>({ method:'eth_sendTransaction', params:[tx] })
  if (!/^0x[0-9a-fA-F]{64}$/.test(hash)) throw new Error(t('Проверьте статус отправки в расширении.', 'Check the transaction in your extension.'))
  return hash
}

export function walletError(error: unknown) {
  if ((error as {code?:number})?.code === 4001) return t('Отменено в кошельке.', 'Cancelled in your wallet.')
  return (error as Error)?.message || t('Не удалось выполнить операцию.', 'Operation failed.')
}
export async function copy(value: string) {
  try {
    await navigator.clipboard.writeText(value)
    notify(t('Скопировано', 'Copied'))
  } catch { notify(t('Не удалось скопировать. Выделите текст вручную.', 'Copy failed. Select the text manually.'), true) }
}
