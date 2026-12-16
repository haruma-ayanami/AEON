<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ArrowDownLeft, ArrowLeftRight, ArrowRight, ArrowUpRight, Copy, Eye, EyeOff, Link2, LoaderCircle, LockKeyhole, Plus, QrCode, RefreshCw, WalletCards, X } from 'lucide-vue-next'
import { api, lang, me, notify, post, t } from './api'
import { assetBalance, copy, formatUnits, linkAddress, nativeAsset, parseUnits, shorten, supportedNetworks, walletError, type AddressInfo, type AssetInfo, type WalletInfo } from './ethereum'
import { methods, rub, type Offer, type Funds } from './market/trading'
import Activity from './components/Activity.vue'
import SendReceive from './components/SendReceive.vue'

const route = useRoute()
const home = computed(() => route.path === '/wallet')
const history = computed(() => route.path === '/history')
const wallets = ref<(WalletInfo & { addresses:AddressInfo[] })[]>([])
const allAddresses = computed(() => wallets.value.flatMap(wallet => wallet.addresses.map(item => ({...item,wallet}))))
const addresses=computed(()=>allAddresses.value.filter(a=>a.wallet.networkId===networkId.value))
const selectedWallets=computed(()=>wallets.value.filter(w=>w.networkId===networkId.value))
const funds = ref<Funds>()
const demo = computed(() => me.value?.isDemo)
const offers = ref<Offer[]>([])
const networkId = ref(Number(route.query.networkId)||1)
const assets=ref<AssetInfo[]>([nativeAsset])
const networks=computed(()=>[...new Map(assets.value.map(a=>[a.networkId,a])).values()])
const networkAssets=computed(()=>assets.value.filter(a=>a.networkId===networkId.value))
const networkNative=computed(()=>networkAssets.value.find(a=>a.assetType==='NATIVE')??networkAssets.value[0]??nativeAsset)
const selectedAsset=ref(Number(route.query.assetId)||1)
const asset=computed(()=>networkAssets.value.find(a=>a.assetId===selectedAsset.value)??networkNative.value)
const selectedBalance=(item:AddressInfo)=>assetBalance(item,asset.value.assetId,networkNative.value.assetId,networkNative.value.symbol)
watch(networkId,()=>{selectedAsset.value=networkNative.value.assetId})
const revision = ref(0)
const loading = ref(false)
const error = ref('')
const modal = ref<HTMLDialogElement>()
const label = ref('')
const busy = ref('')
const dialogError = ref('')
const hidden = ref(localStorage.getItem('aeon.hide') === 'true')
watch(hidden, value => localStorage.setItem('aeon.hide', String(value)))
const total = computed(() => {
  if (!addresses.value.length || addresses.value.some(a => selectedBalance(a)?.amount==null)) return null
  return formatUnits(addresses.value.reduce((sum,item) => sum + parseUnits(selectedBalance(item)!.amount!,asset.value.decimals), 0n),asset.value.decimals)
})
const displayed = computed(() => {
  if (hidden.value) return '••••••'
  if (total.value === null) return addresses.value.length ? '—' : '0'
  return lang.value === 'ru' ? total.value.replace('.', ',') : total.value
})
const displayFunds = (amount?: number) => hidden.value ? '••••' : amount?.toLocaleString(lang.value,{maximumFractionDigits:8}) ?? '—'
let version = 0
async function load() {
  const current = ++version
  loading.value = true
  try {
    const [portfolio, balance, catalog, market] = await Promise.all([
      api<WalletInfo[]>('/wallets'), api<Funds>('/funds'), api<AssetInfo[]>('/assets'),
      demo.value ? api<Offer[]>('/p2p/offers?limit=4') : []
    ])
    const supported=catalog.filter(a=>a.isTestnet && a.chainId===supportedNetworks[a.network])
    const details = await Promise.all(portfolio.filter(w => supported.some(a=>a.networkId===w.networkId) && w.status === 'ACTIVE').map(async wallet => ({
      ...wallet, addresses: await api<AddressInfo[]>('/wallets/' + wallet.walletId + '/addresses')
    })))
    if (version !== current) return
    wallets.value = details
    assets.value = supported
    funds.value = balance
    offers.value = market
    if(!supported.some(a=>a.networkId===networkId.value))networkId.value=supported[0]?.networkId??1
    revision.value++
    error.value = ''
  } catch (e) {
    if (current === version) error.value = walletError(e)
  } finally { if (current === version) loading.value = false }
}
let interval = 0
onMounted(() => {
  load()
  interval = window.setInterval(() => { if (!document.hidden && !busy.value && !loading.value) load() }, 60000)
})
onUnmounted(() => { version++; clearInterval(interval) })
function openCreate() {
  label.value = ''
  dialogError.value = ''
  modal.value?.showModal()
}
async function create() {
  if (!networkId.value || busy.value || !label.value.trim()) return
  busy.value = 'create'
  try {
    await post('/wallets', {label:label.value.trim(), networkId:networkId.value})
    modal.value?.close()
    notify(t('Кошелёк создан. Подключите адрес для синхронизации.', 'Wallet created. Link an address to start syncing.'))
    await load()
  } catch (e) { dialogError.value = walletError(e) }
  finally { busy.value = '' }
}
async function link(walletId:string) {
  if (busy.value) return
  busy.value = walletId
  try {
    const wallet=wallets.value.find(w=>w.walletId===walletId)
    const network=assets.value.find(a=>a.networkId===wallet?.networkId)
    if(!network)throw new Error(t('Сеть недоступна.','Network unavailable.'))
    await linkAddress(walletId,network)
    notify(t('Адрес подтверждён','Address verified'))
    await load()
  } catch (e) { notify(walletError(e),true) }
  finally { busy.value = '' }
}
</script>

<template>
  <div class="stack wallet-screen">
    <div v-if="home || history" class="page-head">
      <h1>{{ home ? t('Кошелёк', 'Wallet') : t('История операций', 'Activity') }}</h1>
      <div class="row">
        <button class="icon-btn" :disabled="loading" @click="load" :aria-label="t('Обновить','Refresh')"><RefreshCw :class="{spin:loading}" :size="17"/></button>
        <button v-if="home && !demo" class="btn" :disabled="!networkId || !!busy" @click="openCreate"><Plus :size="17"/>{{ t('Новый кошелёк','New wallet') }}</button>
        <RouterLink v-else-if="home" class="btn" to="/p2p/new"><Plus :size="17"/>{{ t('Объявление','New offer') }}</RouterLink>
      </div>
    </div>
    <div v-if="error" class="alert" role="alert">{{ error }}<button @click="load">{{ t('Повторить','Retry') }}</button></div>
    <label v-if="!demo && !history && networks.length" class="field network-picker">{{t('Тестовая сеть','Test network')}}
      <select v-model="networkId" :disabled="!!busy"><option v-for="n in networks" :key="n.networkId" :value="n.networkId">{{n.networkName}} · {{n.nativeSymbol}}</option></select>
    </label>
    <div v-if="!revision && loading" class="panel row"><LoaderCircle class="spin"/>{{ t('Загрузка…','Loading…') }}</div>
    <template v-if="revision">
      <div v-if="home || history" :class="home ? 'wallet-grid' : 'stack'">
        <template v-if="home && demo">
          <section class="panel hero">
            <div class="row">
              <span class="eyebrow">{{ t('Доступно · Счёт P2P','Available · P2P account') }}</span>
              <button class="icon-btn" @click="hidden=!hidden" :aria-label="hidden ? t('Показать суммы','Show amounts') : t('Скрыть суммы','Hide amounts')"><EyeOff v-if="hidden" :size="17"/><Eye v-else :size="17"/></button>
            </div>
            <div class="number">{{ displayFunds(funds?.available) }} <small>ETH</small></div>
            <p class="row muted"><LockKeyhole :size="15"/>{{ t('В эскроу','In escrow') }} · {{ displayFunds(funds?.locked) }} ETH</p>
            <div class="row actions">
              <RouterLink class="btn btn-primary" to="/p2p/transfer"><ArrowUpRight :size="17"/>{{ funds?.canClaim ? t('Пополнить','Claim funds') : t('Перевести','Transfer') }}</RouterLink>
              <RouterLink class="btn" to="/p2p/withdraw">{{ t('Вывести','Withdraw') }}</RouterLink>
            </div>
          </section>
          <section class="panel p2p">
            <span class="row"><WalletCards :size="19"/><span class="eyebrow">Ethereum Sepolia</span></span>
            <h2>{{ t('Учебный профиль','Demo account') }}</h2>
            <p class="muted">{{ t('Торгуйте тестовыми ETH внутри AEON. Подключить свой адрес Sepolia можно в личном аккаунте.', 'Trade practice ETH within AEON. Use a personal account to link a Sepolia address.') }}</p>
            <div class="row actions">
              <RouterLink class="text-btn" to="/p2p/deals">{{ t('Мои сделки','My deals') }}<ArrowRight :size="16"/></RouterLink>
            </div>
          </section>
          <section class="panel addresses">
            <div class="page-head"><h2>{{ t('P2P-рынок','P2P market') }}</h2><RouterLink class="text-btn" to="/p2p">{{ t('Все','All') }}<ArrowRight :size="16"/></RouterLink></div>
            <p class="muted empty" v-if="!offers.length">{{ t('Пока нет доступных объявлений.', 'No offers available yet.') }}</p>
            <RouterLink v-for="offer in offers" :key="offer.offerId" class="quote" to="/p2p">
              <span class="page-head"><b>{{ offer.nickname }}</b><b>{{ rub(offer.price) }}</b></span>
              <small>{{ offer.side === 'SELL' ? t('Продаёт ETH','Sells ETH') : t('Покупает ETH','Buys ETH') }} · {{ methods[offer.method] }}</small>
            </RouterLink>
          </section>
        </template>
        <template v-else-if="home">
          <section class="panel hero">
            <div class="row">
              <span class="eyebrow">{{t('Баланс','Balance')}} · {{networkNative.networkName}}</span>
              <button class="icon-btn" @click="hidden=!hidden" :aria-label="hidden ? t('Показать суммы','Show amounts') : t('Скрыть суммы','Hide amounts')"><EyeOff v-if="hidden" :size="17"/><Eye v-else :size="17"/></button>
            </div>
            <label class="field asset-select">{{t('Актив','Asset')}}<select v-model="selectedAsset"><option v-for="a in networkAssets" :key="a.assetId" :value="a.assetId">{{a.symbol}} · {{a.name}}</option></select></label>
            <div class="number" :class="{long:displayed.length>12}">{{ displayed }} <small>{{asset.symbol}}</small></div>
            <p class="muted" v-if="!addresses.length">{{ t('Подключите адрес выбранной сети для получения и отправки активов.', 'Link an address on the selected network to receive and send assets.') }}</p>
            <p class="muted" v-else-if="total === null">{{ t('Ожидаем первую синхронизацию адресов.', 'Waiting for initial address sync.') }}</p>
            <p v-else class="muted">{{ t('Подтверждённые адреса','Verified addresses') }} · {{ addresses.length }}</p>
            <div class="row actions" v-if="addresses.length">
              <RouterLink class="btn btn-primary" :to="{path:'/receive',query:{assetId:asset.assetId,networkId}}"><ArrowDownLeft :size="18"/>{{ t('Получить', 'Receive') }}</RouterLink>
              <RouterLink class="btn" :to="{path:'/send',query:{assetId:asset.assetId,networkId}}"><ArrowUpRight :size="18"/>{{ t('Отправить', 'Send') }}</RouterLink>
            </div>
            <div v-else class="row actions">
              <button v-if="selectedWallets[0]" class="btn btn-primary" :disabled="!!busy" @click="link(selectedWallets[0].walletId)"><Link2 :size="17"/>{{ t('Подключить адрес','Link address') }}</button>
              <button v-else class="btn btn-primary" :disabled="!networkId" @click="openCreate"><Plus :size="17"/>{{ t('Создать кошелёк','Create wallet') }}</button>
            </div>
          </section>
          <section class="panel p2p">
            <RouterLink class="row" to="/p2p/transfer"><ArrowLeftRight :size="18"/><span class="eyebrow">{{ t('Учебный счёт P2P','P2P practice account') }}</span></RouterLink>
            <div class="number">{{ displayFunds(funds?.available) }} <small>ETH</small></div>
            <p class="row muted"><LockKeyhole :size="15"/>{{ t('В эскроу','In escrow') }} · {{ displayFunds(funds?.locked) }} ETH</p>
            <div class="row actions">
              <RouterLink to="/p2p/transfer" class="btn">{{ funds?.canClaim ? t('Пополнить','Claim funds') : t('Перевести','Transfer') }}<ArrowUpRight :size="16"/></RouterLink>
              <RouterLink class="text-btn" to="/p2p/withdraw">{{ t('Вывод','Withdraw') }}<ArrowRight :size="16"/></RouterLink>
            </div>
          </section>
          <section class="panel addresses">
            <div class="page-head"><h2>{{ t('Мои адреса','My addresses') }}</h2><span class="badge">{{ addresses.length }}</span></div>
            <div v-if="!selectedWallets.length" class="empty stack">
              <WalletCards :size="28"/>
              {{ t('Создайте кошелёк и подтвердите адрес подписью в браузерном расширении.', 'Create a wallet and verify your address by signing a message in your browser extension.') }}
            </div>
            <div v-for="wallet in selectedWallets" :key="wallet.walletId" class="wallet-item">
              <div class="page-head"><strong>{{ wallet.label }}</strong>
                <button class="text-btn" @click="link(wallet.walletId)" :disabled="!!busy">
                  <LoaderCircle v-if="busy===wallet.walletId" class="spin" :size="16"/><Plus v-else :size="16"/>
                  {{ t('Адрес','Address') }}
                </button>
              </div>
              <small v-if="!wallet.addresses.length">{{ t('Нет привязанных адресов', 'No linked addresses') }}</small>
              <div v-for="item in wallet.addresses" :key="item.addressId" class="address">
                <div class="page-head">
                  <code :title="item.address">{{ shorten(item.address) }}</code>
                  <div class="row">
                    <button class="icon-btn" @click="copy(item.address)" :aria-label="t('Скопировать адрес','Copy address')"><Copy :size="15"/></button>
                    <RouterLink class="icon-btn" :to="{path:'/receive',query:{id:item.addressId,assetId:asset.assetId,networkId}}" :aria-label="t('Получить','Receive')"><QrCode :size="16"/></RouterLink>
                    <RouterLink class="icon-btn" :to="{path:'/send',query:{id:item.addressId,assetId:asset.assetId,networkId}}" :aria-label="t('Отправить','Send')"><ArrowUpRight :size="17"/></RouterLink>
                  </div>
                </div>
                <div v-if="selectedBalance(item)?.amount!=null" class="balance">
                  {{ hidden ? '••••' : selectedBalance(item)?.amount }} {{asset.symbol}}
                  <small>{{ t('Блок','Block') }} {{ selectedBalance(item)?.blockNumber }} · {{ new Date(selectedBalance(item)!.updatedAt!).toLocaleString(lang) }}</small>
                </div>
                <small v-else>{{ t('Ожидает синхронизации','Waiting for sync') }}</small>
              </div>
            </div>
          </section>
        </template>
        <p v-else class="muted">{{ t('Внутренние операции P2P, переводы ETH и события Transfer токенов с начала наблюдения. Фильтры применяются к загруженным записям.', 'P2P account activity, ETH transfers and token Transfer events since tracking started. Filters apply to loaded records.') }}</p>
        <Activity :items="allAddresses" :assets="assets" :compact="home" :hidden="hidden && home" :revision="revision"/>
      </div>
      <SendReceive v-else :key="route.fullPath+networkId" :items="addresses" :assets="networkAssets" :selected-asset="Number(route.query.assetId)||networkNative.assetId" :selected="String(route.query.id||'')" :sending="route.path==='/send'"/>
    </template>
    <dialog ref="modal" class="panel">
      <form class="stack" @submit.prevent="create">
        <div class="page-head"><h2>{{ t('Новый кошелёк','New wallet') }}</h2><button type="button" class="icon-btn" @click="modal?.close()" :aria-label="t('Закрыть','Close')"><X/></button></div>
        <div v-if="dialogError" class="alert">{{ dialogError }}</div>
        <label class="field">{{ t('Название','Name') }}<input v-model="label" required maxlength="100" :placeholder="t('Например, Основной','e.g. Main wallet')" autofocus/></label>
        <p class="muted">{{networkNative.networkName}}. {{ t('После создания подтвердите адрес через расширение. Ключи остаются в вашем кошельке.', 'Verify your address with the browser extension after creation. Your keys stay in your wallet.') }}</p>
        <button class="btn btn-primary" :disabled="!!busy || !label.trim()">{{ t('Создать','Create') }}</button>
      </form>
    </dialog>
  </div>
</template>
<style scoped>
.wallet-screen {gap:23px}
.wallet-grid {display:grid; grid-template-columns:minmax(0,1.65fr) minmax(320px,1fr); gap:20px; align-items:start}
.hero,.p2p {position:relative; overflow:hidden; min-height:252px; height:100%; display:flex; flex-direction:column; justify-content:center; gap:9px}
.hero {padding:24px 28px; isolation:isolate; border-radius:26px}
.hero::before,.hero::after {position:absolute; content:''; inset:0; z-index:-1}
.hero::before {background:radial-gradient(circle at 95% 70%,var(--green) 0%,transparent 42%), linear-gradient(160deg,transparent 58%,var(--green)); opacity:.5; mask-image:radial-gradient(circle,#000 45%,transparent 53%); mask-size:9px 9px}
.hero::after {background:linear-gradient(125deg,var(--panel) 22%,transparent 100%)}
.asset-select {max-width:280px;position:relative}
.network-picker {max-width:350px}
.number {font:600 clamp(38px,4.3vw,60px)/1.07 var(--display); letter-spacing:-.04em; font-variant-numeric:tabular-nums; overflow-wrap:anywhere}
.number small {font:500 .47em var(--display); letter-spacing:0}
.number.long {font-size:clamp(23px,2.4vw,36px)}
.actions {margin-top:auto; padding-top:20px}
.actions .btn:not(.btn-primary) {background:var(--panel)}
.actions .btn:hover {border-color:var(--muted)}
.p2p .number {font-size:clamp(30px,2.6vw,42px); margin-top:14px}
.p2p .muted {gap:6px; font-size:13px}
.p2p .actions {justify-content:space-between}
.addresses {grid-column:2; grid-row:2}
.addresses h2 {font-size:20px}
.quote {display:grid; gap:4px; padding:16px 0; border-bottom:1px solid var(--line); overflow-wrap:anywhere}
.quote:hover {color:var(--green)}
.quote b {font-weight:550; max-width:100%}
.quote:last-child {padding-bottom:0; border:0}
.empty {color:var(--muted); line-height:1.55; padding-top:22px}
.empty svg {color:var(--green)}
.wallet-item {margin-top:20px; border-top:1px solid var(--line); padding-top:16px}
.wallet-item strong {overflow-wrap:anywhere; max-width:100%}
.wallet-item .text-btn {color:var(--green); font-size:13px}
.wallet-item>small {display:block; margin-top:8px}
.address {padding-top:10px}
.address .row {gap:0}
.address code {font:13px var(--mono); color:var(--muted)}
.balance {display:grid; gap:3px; font-weight:550; overflow-wrap:anywhere; font-variant-numeric:tabular-nums}
.balance small {font-size:11px}
dialog form {gap:22px}
@media(max-width:1180px) and (min-width:1021px),(max-width:820px) {
  .wallet-grid {grid-template-columns:minmax(0,1fr)}
  .addresses {grid-column:auto; grid-row:auto}
  .hero,.p2p {min-height:0; padding:20px}
  .p2p .number {margin-top:4px}
  .actions {padding-top:12px; gap:8px}
  .actions .btn {padding:9px 14px}
}
@media(max-width:450px){
  .wallet-screen>.page-head .row {gap:0}
  .wallet-screen>.page-head .btn {padding:8px 11px; font-size:13px}
  .hero .row {gap:6px}
  .hero .eyebrow {font-size:10px}
  .hero .btn {font-size:13px; padding:8px 12px}
}
</style>
