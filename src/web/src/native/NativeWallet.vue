<script setup lang="ts">
import {computed,nextTick,onMounted,onUnmounted,ref,watch} from 'vue'
import {ArrowDownLeft,ArrowUpRight,Copy,ExternalLink,Eye,LoaderCircle,Plus,QrCode,RefreshCw,ShieldAlert,X} from 'lucide-vue-next'
import QRCode from 'qrcode'
import {useRouter} from 'vue-router'
import {api,post,me,t,lang,notify,logout} from '../api'
import {quantity,stale,explorer,receiveUri,mergeTransfers,pageSize,type NativeAddress,type NativeTransfer,type NativeAsset,type WatchWallet} from './native'
import './native.css'

const assets=ref<NativeAsset[]>([]),wallets=ref<WatchWallet[]>([]),addresses=ref<NativeAddress[]>([])
const router=useRouter()
async function register(){await logout();await router.push('/register')}
const walletId=ref(''),addressId=ref('')
const wallet=computed(()=>wallets.value.find(w=>w.walletId===walletId.value))
const asset=computed(()=>assets.value.find(a=>a.networkId===wallet.value?.networkId))
const selected=computed(()=>addresses.value.find(a=>a.addressId===addressId.value))
const path=computed(()=>'/native/wallets/'+walletId.value+'/addresses')
const loading=ref(false),busy=ref(false),error=ref(''),actionError=ref('')
const label=ref(''),rawAddress=ref(''),networkId=ref(4),walletLabel=ref('')
const adding=ref<'wallet'|'address'|null>(null),qr=ref(''),qrOpen=ref(false),qrBusy=ref(false)
const dialog=ref<HTMLDialogElement>()
watch(adding,async value=>{
  await nextTick()
  if(value&&!dialog.value?.open)dialog.value?.showModal()
  if(!value&&dialog.value?.open)dialog.value.close()
})
const transfers=ref<NativeTransfer[]>([]),historyLoading=ref(false),historyError=ref(''),hasMore=ref(false),offset=ref(0)
const now=ref(Date.now())
let version=0,historyVersion=0,qrVersion=0
function message(e:unknown){return e instanceof Error?e.message:t('Не удалось получить данные','Unable to load data')}
function when(value?:string|null){return value&&Number.isFinite(Date.parse(value))?new Date(value).toLocaleString(lang.value,{dateStyle:'medium',timeStyle:'short'}):'—'}
async function load(){
  const rev=++version
  loading.value=true
  error.value=''
  try{
    const [catalog,all]=await Promise.all([api<NativeAsset[]>('/assets'),api<WatchWallet[]>('/wallets')])
    if(rev!==version)return
    assets.value=catalog.filter(a=>['SOL_DEVNET','BTC_TESTNET'].includes(a.network))
    wallets.value=all.filter(w=>w.status==='ACTIVE'&&assets.value.some(a=>a.networkId===w.networkId))
    if(!wallets.value.some(w=>w.walletId===walletId.value))walletId.value=wallets.value[0]?.walletId??''
    if(!assets.value.some(a=>a.networkId===networkId.value))networkId.value=assets.value[0]?.networkId??4
    if(walletId.value)await loadAddresses()
    else addresses.value=[]
  }catch(e){if(rev===version)error.value=message(e)}
  finally{if(rev===version)loading.value=false}
}
let addressVersion=0
async function loadAddresses(){
  const id=walletId.value,rev=++addressVersion
  if(!id){addresses.value=[];return}
  const result=await api<NativeAddress[]>('/native/wallets/'+id+'/addresses')
  if(id!==walletId.value||rev!==addressVersion)return
  addresses.value=result
  if(!result.some(a=>a.addressId===addressId.value))addressId.value=result[0]?.addressId??''
}
async function loadHistory(more=false){
  const wallet=walletId.value,address=addressId.value
  const rev=++historyVersion
  if(!wallet||!address){transfers.value=[];hasMore.value=false;return}
  historyLoading.value=true
  historyError.value=''
  const next=more?offset.value:0
  try{
    const rows=await api<NativeTransfer[]>('/native/wallets/'+wallet+'/addresses/'+address+'/transfers?offset='+next+'&limit='+pageSize)
    if(rev!==historyVersion||wallet!==walletId.value||address!==addressId.value)return
    transfers.value=mergeTransfers(more?transfers.value:[],rows)
    offset.value=next+rows.length
    hasMore.value=rows.length===pageSize
  }catch(e){if(rev===historyVersion)historyError.value=message(e)}
  finally{if(rev===historyVersion)historyLoading.value=false}
}
watch(walletId,async()=>{
  addresses.value=[]
  addressId.value=''
  error.value=''
  try{await loadAddresses()}catch(e){error.value=message(e)}
})
watch(addressId,()=>{transfers.value=[];offset.value=0;void loadHistory()})
watch([()=>selected.value?.address,()=>asset.value?.network],async([address,code])=>{
  const rev=++qrVersion
  qr.value=''
  qrOpen.value=false
  if(!address||!code)return
  qrBusy.value=true
  try{
    const image=await QRCode.toDataURL(receiveUri(code,address),{width:360,margin:3,errorCorrectionLevel:'M'})
    if(rev===qrVersion)qr.value=image
  }catch{notify(t('Не удалось создать QR-код','Unable to create QR code'),true)}
  finally{if(rev===qrVersion)qrBusy.value=false}
})
async function refresh(){
  if(loading.value||busy.value)return
  await load()
  await loadHistory()
}
async function submit(){
  if(busy.value)return
  busy.value=true
  actionError.value=''
  try{
    if(adding.value==='wallet'){
      const created=await post<WatchWallet>('/wallets',{networkId:networkId.value,label:walletLabel.value.trim()})
      wallets.value.push(created)
      walletId.value=created.walletId
      walletLabel.value=''
    }else{
      const created=await post<NativeAddress>(path.value,{address:rawAddress.value.trim(),label:label.value.trim()})
      await loadAddresses()
      addressId.value=created.addressId
      rawAddress.value=label.value=''
    }
    adding.value=null
    notify(t('Сохранено','Saved'))
  }catch(e){actionError.value=message(e)}
  finally{busy.value=false}
}
async function copy(value:string){
  try{await navigator.clipboard.writeText(value);notify(t('Скопировано','Copied'))}
  catch{notify(t('Выделите и скопируйте адрес вручную','Select and copy the address manually'),true)}
}
function openAdd(kind:'wallet'|'address'){adding.value=kind;actionError.value=''}
const timer=window.setInterval(()=>{
  now.value=Date.now()
  if(document.hidden||busy.value||adding.value)return
  void loadAddresses().then(()=>{error.value='';return loadHistory()}).catch(e=>{error.value=message(e)})
},30000)
onMounted(()=>{void load()})
onUnmounted(()=>{clearInterval(timer);version++;addressVersion++;historyVersion++;qrVersion++})
</script>
<template>
  <section class="native-page">
    <header class="page-head"><div><p class="eyebrow">{{t('Bitcoin · Solana','Bitcoin · Solana')}}</p><h1 class="page-title">{{t('Наблюдение за адресами','Watch addresses')}}</h1></div>
      <div class="row"><button class="btn" :disabled="loading||busy" @click="refresh"><RefreshCw :size="16" :class="{spin:loading}"/>{{t('Обновить','Refresh')}}</button>
      <button class="btn btn-primary" v-if="!me?.isDemo" @click="openAdd('wallet')" :disabled="busy||!assets.length"><Plus :size="16"/>{{t('Кошелёк','Wallet')}}</button></div>
    </header>
    <div class="native-note"><Eye :size="20"/><p>{{t('Наблюдаемый адрес, владение не подтверждено. AEON читает публичные данные Bitcoin Testnet и Solana Devnet. Приватные ключи и подпись не запрашиваются.','Watch-only address. Ownership is not verified. AEON reads public Bitcoin Testnet and Solana Devnet data. No private key or signature is requested.')}}</p></div>
    <div class="alert" v-if="error" role="alert">{{error}}<button class="btn" @click="load">{{t('Повторить','Retry')}}</button></div>
    <div class="panel native-empty" v-if="loading&&!wallets.length"><LoaderCircle class="spin"/>{{t('Загрузка…','Loading…')}}</div>
    <div class="panel native-empty" v-else-if="!wallets.length">
      <Eye :size="34"/><h2>{{t('Адреса под наблюдением','Addresses on your watchlist')}}</h2>
      <p>{{me?.isDemo?t('Создайте личный аккаунт для наблюдения за адресами. Учебный профиль предназначен для P2P.','Create a personal account to watch addresses. Demo profiles are for P2P practice.'):t('Создайте кошелёк в тестовой сети и добавьте публичный адрес. Баланс появится после синхронизации.','Create a testnet wallet and add a public address. Its balance appears after synchronization.')}}</p>
      <button v-if="me?.isDemo" class="btn" @click="register">{{t('Выйти и создать аккаунт','Sign out and create an account')}}</button>
      <button v-else class="btn btn-primary" @click="openAdd('wallet')" :disabled="!assets.length">{{t('Создать кошелёк','Create wallet')}}</button>
    </div>
    <template v-if="wallets.length">
      <div class="native-controls">
        <label class="field">{{t('Кошелёк и сеть','Wallet and network')}}<select v-model="walletId"><option v-for="w in wallets" :key="w.walletId" :value="w.walletId">{{w.label}} · {{assets.find(a=>a.networkId===w.networkId)?.networkName||assets.find(a=>a.networkId===w.networkId)?.network}}</option></select></label>
        <label v-if="addresses.length" class="field">{{t('Наблюдаемый адрес','Watched address')}}<select v-model="addressId"><option v-for="a in addresses" :key="a.addressId" :value="a.addressId">{{a.label}} · {{a.address.slice(0,8)}}…{{a.address.slice(-6)}}</option></select></label>
        <button class="btn" @click="openAdd('address')" :disabled="busy||!walletId"><Plus :size="16"/>{{t('Добавить адрес','Add address')}}</button>
      </div>
      <div v-if="!addresses.length" class="panel native-empty"><p>{{t('В этом кошельке пока нет наблюдаемых адресов.','There are no watched addresses in this wallet yet.')}}</p></div>
      <template v-if="selected&&asset">
        <div class="native-grid">
          <section class="panel native-balance">
            <div class="row"><span class="test-label">{{asset.networkName||asset.network}}</span><span class="badge">{{t('Только наблюдение','Watch only')}}</span></div>
            <small>{{t('Подтверждённый баланс','Confirmed balance')}}</small>
            <strong>{{quantity(selected.balance?.confirmed,lang)}} <span>{{asset.symbol}}</span></strong>
            <div class="native-split"><span>{{t('Неподтверждённое изменение','Pending change')}}</span><b>{{quantity(selected.balance?.pending,lang)}} {{asset.symbol}}</b></div>
            <small v-if="asset.network==='SOL_DEVNET'">{{t('Solana читается на уровне finalized. Неподтверждённые операции здесь не учитываются.','Solana uses finalized state. Pending operations are not included here.')}}</small>
            <div class="native-sync" :class="{warning:!!selected.error||stale(selected.balance,now)}">
              <span class="native-dot"/><span>{{selected.error==='HISTORY_UNAVAILABLE'?t('Баланс обновлён. История временно недоступна.','Balance updated. History is temporarily unavailable.'):selected.error?t('Ошибка синхронизации. Показаны последние данные.','Sync failed. Showing the last known state.'):!selected.balance?t('Ожидает синхронизации','Awaiting sync'):stale(selected.balance,now)?t('Данные устарели','Data is stale'):t('Синхронизировано','Synchronized')}}</span>
            </div>
            <div class="native-split"><small>{{when(selected.balance?.updatedAt)}}</small><small v-if="selected.balance?.blockNumber!=null">{{asset.network==='SOL_DEVNET'?'Slot':'Block'}} {{selected.balance.blockNumber}}</small></div>
            <a v-if="asset.network==='SOL_DEVNET'" class="btn" href="https://faucet.solana.com/" target="_blank" rel="noopener noreferrer">{{t('Тестовые SOL · Solana Faucet','Test SOL · Solana Faucet')}}<ExternalLink :size="15"/></a>
          </section>
          <section class="panel native-address">
            <h2>{{selected.label||t('Публичный адрес','Public address')}}</h2>
            <p class="muted">{{t('Владение этим адресом не подтверждено. Сверяйте сеть и адрес в своём кошельке.','Ownership of this address is not verified. Check the network and address in your wallet.')}}</p>
            <code>{{selected.address}}</code>
            <div class="row"><button class="btn" @click="copy(selected.address)"><Copy :size="16"/>{{t('Копировать','Copy')}}</button><button class="btn" :disabled="!qr||qrBusy" @click="qrOpen=!qrOpen"><QrCode :size="16"/>QR</button><a class="icon-btn" :href="explorer(asset.network,'address',selected.address)" target="_blank" rel="noopener noreferrer" :aria-label="t('Открыть обозреватель','Open explorer')"><ExternalLink :size="18"/></a></div>
            <div v-if="qrOpen" class="native-qr"><img :src="qr" alt="Address QR" width="220" height="220"/><small>{{asset.networkName||asset.network}} · {{t('Тестовая сеть','Testnet')}}</small></div>
          </section>
        </div>
        <section class="panel native-history">
          <div class="page-head"><h2>{{t('История изменений','Balance changes')}}</h2><a class="btn" :href="explorer(asset.network,'address',selected.address)" target="_blank" rel="noopener noreferrer">{{t('Обозреватель','Explorer')}}<ExternalLink :size="15"/></a></div>
          <p class="muted">{{t('История показывает чистые изменения баланса, включая комиссии и ренту. Доступен ограниченный перечень последних операций.','History shows net balance changes, including fees and rent. Only a limited set of recent operations is available.')}}</p>
          <div class="alert" v-if="historyError" role="alert">{{historyError}}<button class="btn" @click="loadHistory()">{{t('Повторить','Retry')}}</button></div>
          <p v-if="!transfers.length" class="native-empty">{{historyLoading?t('Загрузка…','Loading…'):t('Наблюдаемые операции пока не найдены.','No observed operations found yet.')}}</p>
          <article v-for="tx in transfers" :key="tx.txHash" class="native-tx">
            <span class="native-tx-icon"><ArrowDownLeft v-if="tx.direction==='IN'"/><ArrowUpRight v-else/></span>
            <div class="native-tx-main"><b>{{tx.direction==='IN'?t('Увеличение баланса','Balance increase'):tx.direction==='OUT'?t('Уменьшение баланса','Balance decrease'):t('Операция','Operation')}}</b><small>{{when(tx.createdAt)}} · {{tx.status==='CONFIRMED'?t('Подтверждена','Confirmed'):tx.status==='FAILED'?t('Ошибка','Failed'):t('Ожидает подтверждения','Pending')}}</small><a :href="explorer(asset.network,'tx',tx.txHash)" target="_blank" rel="noopener noreferrer">{{tx.txHash.slice(0,10)}}…{{tx.txHash.slice(-8)}} <ExternalLink :size="12"/></a></div>
            <b class="native-amount" :class="{positive:tx.direction==='IN'}">{{tx.direction==='IN'?'+':tx.direction==='OUT'?'−':''}}{{quantity(tx.amount,lang)}} <small>{{asset.symbol}}</small></b>
          </article>
          <button v-if="hasMore" class="btn" :disabled="historyLoading" @click="loadHistory(true)">{{historyLoading?t('Загрузка…','Loading…'):t('Загрузить ещё','Load more')}}</button>
        </section>
      </template>
    </template>
    <dialog ref="dialog" class="panel native-dialog" @cancel="busy&&$event.preventDefault()" @close="adding=null" :aria-label="adding==='wallet'?t('Новый кошелёк','New wallet'):t('Новый адрес','New address')">
      <section v-if="adding">
        <div class="page-head"><h2>{{adding==='wallet'?t('Новый кошелёк наблюдения','New watch wallet'):t('Добавить публичный адрес','Add a public address')}}</h2><button class="icon-btn" :disabled="busy" @click="adding=null" :aria-label="t('Закрыть','Close')"><X/></button></div>
        <form @submit.prevent="submit">
          <template v-if="adding==='wallet'">
            <label class="field">{{t('Тестовая сеть','Test network')}}<select v-model.number="networkId"><option v-for="a in assets" :key="a.networkId" :value="a.networkId">{{a.networkName||a.network}}</option></select></label>
            <label class="field">{{t('Название','Label')}}<input v-model.trim="walletLabel" required maxlength="100" autocomplete="off"/></label>
          </template>
          <template v-else>
            <span class="test-label">{{asset?.networkName||asset?.network}}</span>
            <label class="field">{{t('Название адреса','Address label')}}<input v-model.trim="label" required maxlength="100" autocomplete="off"/></label>
            <label class="field">{{t('Публичный адрес','Public address')}}<textarea v-model.trim="rawAddress" required maxlength="100" rows="2" spellcheck="false" autocomplete="off"/></label>
            <div class="native-note"><ShieldAlert :size="18"/><p>{{t('Добавляйте только публичный адрес. Не вводите seed-фразу или приватный ключ. Подтверждение владения не выполняется.','Enter a public address only. Never enter a seed phrase or private key. Ownership is not verified.')}}</p></div>
          </template>
          <div v-if="actionError" class="alert" role="alert">{{actionError}}</div>
          <button class="btn btn-primary" :disabled="busy"><LoaderCircle v-if="busy" class="spin" :size="17"/>{{t('Сохранить','Save')}}</button>
        </form>
      </section>
    </dialog>
  </section>
</template>
