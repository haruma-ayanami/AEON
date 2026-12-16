<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { ArrowDownLeft, ArrowLeftRight, ArrowRight, ArrowUpRight, ChevronRight, Copy, Download, Search, X } from 'lucide-vue-next'
import { api, lang, t } from '../api'
import { copy, explorerLink, type AddressInfo, type AssetInfo, type Transfer, type WalletInfo } from '../ethereum'
import type { Entry } from '../market/trading'

const props = defineProps<{ items:(AddressInfo & {wallet:WalletInfo})[]; assets:AssetInfo[]; compact:boolean; hidden:boolean; revision: number }>()
const selectedAsset=ref('all')
const source = ref('all')
const direction = ref('all')
const search = ref('')
const from = ref('')
const until = ref('')
const busy = ref(false)
const error = ref('')
const limit = ref(25)
const chain = ref<Transfer[]>([])
const internal = ref<Entry[]>([])
const hasMore = ref(false)
const addresses = computed(() => new Set(props.items.map(a => a.wallet.networkId+':'+a.address)))
const networks=computed(()=>[...new Map(props.assets.map(a=>[a.networkId,a])).values()])
const operations = computed<Record<string,string>>(() => ({
  DEPOSIT:t('Пополнение','Deposit'), TRANSFER:t('Перевод','Transfer'),
  ESCROW_LOCK:t('Резерв эскроу','Escrow hold'), ESCROW_RELEASE:t('Выпуск эскроу','Escrow release'),
  ESCROW_REFUND:t('Возврат эскроу','Escrow refund'),
  WITHDRAWAL:t('Учебный вывод', 'Practice withdrawal'),
  WITHDRAWAL_REFUND:t('Возврат вывода', 'Withdrawal refund')
  ,WITHDRAWAL_HOLD:t('Резерв вывода','Withdrawal hold'),WITHDRAWAL_REVERT:t('Возврат вывода','Withdrawal refund'),WITHDRAWAL_SETTLE:t('Учебное списание','Practice debit')
}))
let version = 0
async function collect<T>(path:string, count:number, pageSize:number) {
  const rows:T[] = []
  while (rows.length < count) {
    const n = Math.min(count-rows.length, pageSize)
    const page = await api<T[]>(path + (path.includes('?')?'&':'?')+'offset=' + rows.length + '&limit=' + n)
    rows.push(...page)
    if (page.length < n) break
  }
  return rows
}
async function load() {
  const current = ++version
  busy.value = true
  const n = props.compact ? 5 : limit.value + 1
  try {
    const [journal, external] = await Promise.all([
      collect<Entry>('/funds/history', n, 100),
      Promise.all(props.items.flatMap(item => props.assets.filter(a=>a.networkId===item.wallet.networkId).map(async asset=>{
        const txs=await collect<Transfer>('/wallets/'+item.wallet.walletId+'/addresses/'+item.addressId+'/transfers?assetId='+asset.assetId,n,100)
        return txs.map(tx=>({...tx,assetId:asset.assetId,symbol:asset.symbol,networkId:asset.networkId}))
      })))
    ])
    if (current !== version) return
    hasMore.value = journal.length === n || external.some(rows => rows.length === n)
    internal.value = journal
    chain.value = [...new Map(external.flat().map(tx => [tx.txHash+':'+tx.assetId+':'+tx.position,tx])).values()]
    error.value = ''
  } catch (e) {
    if (current === version) error.value = (e as Error).message
  } finally { if (current === version) busy.value = false }
}
watch(() => [props.revision, props.compact, limit.value], load, {immediate:true})
onBeforeUnmount(() => { version++ })

const date = (value:string) => new Date(value).toLocaleString(lang.value,{day:'2-digit', month:'short',year:'numeric',hour:'2-digit',minute:'2-digit'})
const rows = computed(() => {
  const entries = internal.value.map(item => ({
    id:item.journalId, assetId:1, symbol:'ETH', type:item.amount < 0 ? 'OUT' : 'IN', source:'P2P', date:item.createdAt,
    amount:Math.abs(item.amount).toLocaleString(lang.value,{maximumFractionDigits:8}),
    title:operations.value[item.operation] || item.operation, journal:item, transfer:null
  }))
  const transfers = chain.value.map(item => {
    const type = addresses.value.has(item.networkId+':'+item.from) && addresses.value.has(item.networkId+':'+item.to) ? 'SELF' : item.direction
    return {
      id:item.txHash+':'+item.assetId+':'+item.position, assetId:item.assetId, symbol:item.symbol??'ETH', type, source:props.assets.find(a=>a.assetId===item.assetId)?.networkName??'EVM', date:item.blockTime,
      amount:item.amount, transfer:item, journal:null,
      title:type === 'SELF' ? t('Между своими адресами','Between own addresses') :
        type === 'IN' ? t('Получено','Received') : t('Отправлено','Sent')
    }
  })
  const all = [...entries, ...transfers].sort((a,b) => Date.parse(b.date)-Date.parse(a.date))
  if (props.compact) return all.slice(0,5)
  return all.filter(row =>
    (source.value === 'all' || row.source === source.value) &&
    (selectedAsset.value==='all'||row.assetId===Number(selectedAsset.value)) &&
    (direction.value === 'all' || row.type === direction.value) &&
    (!from.value || Date.parse(row.date) >= Date.parse(from.value + 'T00:00:00')) &&
    (!until.value || Date.parse(row.date) <= Date.parse(until.value + 'T23:59:59.999')) &&
    JSON.stringify(row).toLowerCase().includes(search.value.trim().toLowerCase()))
})
const detail = ref<(typeof rows.value)[number]>()
const modal = ref<HTMLDialogElement>()
function inspect(row:typeof rows.value[number]) {
  detail.value = row
  modal.value?.showModal()
}

function exportCsv() {
  const headers = [t('Время UTC','UTC time'), t('Тип','Type'), t('Счёт','Account'), t('Направление','Direction'),
    t('Сумма','Amount'),t('Актив','Asset'),t('ID актива','Asset ID'),t('Откуда','From'), t('Куда','To'), 'ID', t('Сделка','Deal'), t('Описание','Description')]
  // Quote delimiters, strip record controls and neutralize formula prefixes before opening in Excel.
  const escape = (input:string) => {
    const text = input.replace(/[\x00-\x1f]/g, ' ')
    return '"' + (/^[\s\uFEFF]*[=+@\-＝＋＠－]/u.test(text) ? "'" : '') + text.replaceAll('"', '""') + '"'
  }
  const lines = rows.value.map(row => [
    new Date(row.date).toISOString(), row.title, row.source, row.type,
    row.transfer?.amount ?? Math.abs(row.journal?.amount ?? 0).toFixed(8),
    row.symbol,String(row.assetId),
    row.transfer?.from ?? '', row.transfer?.to ?? '', row.id, row.journal?.dealId ?? '', row.journal?.description ?? ''
  ])
  const csv = [headers, ...lines].map(line => line.map(escape).join(lang.value === 'ru' ? ';' : ',')).join('\r\n')
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob(['\uFEFF', csv], {type:'text/csv;charset=utf-8'}))
  link.download = 'AEON-' + new Date().toISOString().slice(0,10) + '.csv'
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 5000)
}
</script>
<template>
  <section class="panel activity">
    <div v-if="compact" class="page-head">
      <h2>{{ t('Последние операции','Recent activity') }}</h2>
      <RouterLink class="text-btn" to="/history">{{ t('Все','All') }}<ArrowRight :size="16"/></RouterLink>
    </div>
    <div v-else class="filters">
      <label class="field search">{{ t('Поиск','Search') }}
        <span><Search :size="16"/><input type="search" v-model="search" :placeholder="t('Хэш, адрес или сумма','Hash, address or amount')"/></span>
      </label>
      <label class="field">{{ t('Счёт','Account') }}
        <select v-model="source"><option value="all">{{ t('Все','All') }}</option><option>P2P</option><option v-for="n in networks" :key="n.networkId">{{n.networkName}}</option></select>
      </label>
      <label class="field">{{t('Актив','Asset')}}<select v-model="selectedAsset"><option value="all">{{t('Все','All')}}</option><option v-for="a in assets" :key="a.assetId" :value="String(a.assetId)">{{a.symbol}} · {{a.networkName}} · #{{a.assetId}}</option></select></label>
      <label class="field">{{ t('Направление','Direction') }}
        <select v-model="direction"><option value="all">{{ t('Все','All') }}</option><option value="IN">{{ t('Входящие','Incoming') }}</option>
          <option value="OUT">{{ t('Исходящие','Outgoing') }}</option><option value="SELF">{{ t('Свои','Self') }}</option></select>
      </label>
      <label class="field">{{ t('С','From') }}<input type="date" v-model="from" :max="until"/></label>
      <label class="field">{{ t('По','To') }}<input type="date" v-model="until" :min="from"/></label>
    </div>
    <div v-if="!compact" class="page-head">
      <small>{{ t('Показано операций', 'Activity shown') }} · {{ rows.length }}</small>
      <button class="btn" :disabled="busy || !rows.length" @click="exportCsv"><Download :size="16"/>{{ t('Выгрузить показанные в CSV','Export visible rows as CSV') }}</button>
    </div>
    <div class="alert" v-if="error">{{ error }} <button @click="load">{{ t('Повторить','Retry') }}</button></div>
    <p v-if="!rows.length" class="muted empty">{{ busy ? t('Загрузка…','Loading…') : t('Нет операций для отображения','No activity to show') }}</p>
    <button class="entry" v-for="row in rows" :key="row.id" @click="inspect(row)">
      <span class="symbol" :class="{income:row.type==='IN'}"><ArrowDownLeft v-if="row.type==='IN'"/><ArrowUpRight v-else-if="row.type==='OUT'"/><ArrowLeftRight v-else/></span>
      <span><b>{{ row.title }}</b><small>{{ row.source }} · {{ date(row.date) }}</small></span>
      <span class="amount" :class="{income:row.type==='IN'}">
        {{ hidden ? '••••' : (row.type === 'IN' ? '+' : row.type === 'OUT' ? '−' : '') + row.amount }} {{row.symbol}}
      </span>
      <ChevronRight class="muted" :size="16"/>
    </button>
    <button v-if="hasMore && !compact" class="btn more" :disabled="busy" @click="limit+=25">{{ t('Загрузить ещё','Load more') }}</button>
    <dialog ref="modal" class="panel">
      <div v-if="detail" class="stack">
        <div class="page-head"><h2>{{ detail.title }}</h2><button class="icon-btn" @click="modal?.close()" :aria-label="t('Закрыть','Close')"><X/></button></div>
        <h3>{{ hidden ? '••••' : detail.amount }} {{detail.symbol}} · {{ detail.source }}</h3>
        <p class="muted">{{ date(detail.date) }}</p>
        <template v-if="detail.transfer">
          <div class="field">{{ t('Отправитель','From') }}<code>{{ detail.transfer.from }}</code></div>
          <div class="field">{{ t('Получатель','To') }}<code>{{ detail.transfer.to }}</code></div>
          <p>{{ t('Блок','Block') }} {{ detail.transfer.blockNumber }}</p>
          <code>{{ detail.transfer.txHash }}</code>
          <small v-if="detail.transfer.position>=0">{{t('Позиция события','Log position')}} · {{detail.transfer.position}}</small>
          <button class="btn" @click="copy(detail.transfer.txHash)"><Copy :size="17"/>{{ t('Скопировать хэш','Copy hash') }}</button>
          <a v-if="explorerLink(assets.find(a=>a.assetId===detail?.assetId),detail.transfer.txHash)" class="btn btn-primary" :href="explorerLink(assets.find(a=>a.assetId===detail?.assetId),detail.transfer.txHash)" target="_blank" rel="noopener noreferrer">{{t('Обозреватель','Explorer')}} <ArrowUpRight :size="18"/></a>
        </template>
        <template v-else-if="detail.journal">
          <p>{{ detail.journal.description }}</p>
          <p v-if="!hidden">{{ t('Остаток после операции','Balance after transaction') }}: {{ detail.journal.balanceAfter }} ETH</p>
          <code>{{ detail.id }}</code>
          <RouterLink v-if="detail.journal.dealId" :to="'/p2p/deals/'+detail.journal.dealId" class="btn">{{ t('Открыть сделку','Open deal') }}</RouterLink>
        </template>
      </div>
    </dialog>
  </section>
</template>
<style scoped>
.filters {display:flex; flex-wrap:wrap; gap:12px; margin-bottom:22px}
.filters label {flex:1 1 124px}
.filters .search {flex:2 1 208px}
.search span {position:relative}
.search input {padding-left:36px}
.search svg {position:absolute; left:12px; top:14px}
.entry {display:grid; grid-template-columns:38px minmax(0,1fr) auto 16px; width:100%; align-items:center; gap:12px; padding:16px 0; text-align:left; border-bottom:1px solid var(--line)}
.entry:hover {background:var(--hover)}
.entry b {display:block; font-weight:550; margin-bottom:3px}
.entry:last-of-type {border-bottom:0}
.symbol {display:grid; place-items:center; background:var(--surface); width:38px; height:38px; border-radius:50%}
.symbol svg {width:19px}
.income {color:var(--green)}
.symbol.income {background:var(--soft)}
.amount {font-weight:550; font-variant-numeric:tabular-nums; text-align:right; max-width:15em; overflow-wrap:anywhere}
.page-head {margin-bottom:6px}
.empty {padding:28px 0; text-align:center}
.more {display:flex; margin:16px auto 0}
code {font:13px/1.6 var(--mono); color:var(--text); overflow-wrap:anywhere}
@media(max-width:620px){
  .entry {gap:8px; grid-template-columns:34px minmax(0,1fr) minmax(70px,37%)}
  .entry>svg {display:none}
  .symbol {width:32px; height:32px}
  .entry small {font-size:11px}
}
</style>
