<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch, type Component } from 'vue'
import { useRouter } from 'vue-router'
import { ArrowDownLeft, ArrowUpRight, BadgeCheck, CornerDownLeft, FilePlus2, HandCoins, List, Search, Settings, Users, WalletCards, X } from 'lucide-vue-next'
import { me, t } from '../api'

interface Page {to:string;name:string;icon:Component}
const props = defineProps<{nav:Page[]}>()
const router = useRouter()
const dialog = ref<HTMLDialogElement>()
const input = ref<HTMLInputElement>()
const query = ref('')
const selected = ref(0)
const all = computed<Page[]>(() => [
  ...props.nav,
  ...(import.meta.env.VITE_NATIVE_CHAINS_ENABLED==='true' ? [{ to:'/native', name:t('Наблюдаемые адреса BTC · SOL','Watched BTC · SOL addresses'), icon:WalletCards }] : []),
  { to:'/p2p/transfer', name:t('Счёт P2P · внутренний перевод','P2P account · internal transfer'), icon:WalletCards },
  { to:'/p2p/withdraw', name:t('Учебный вывод', 'Practice withdrawal'), icon:ArrowUpRight },
  { to:'/p2p/deals', name:t('Мои сделки', 'My deals'), icon:HandCoins },
  { to:'/p2p/offers', name:t('Мои объявления','My offers'), icon:List },
  { to:'/p2p/new', name:t('Создать объявление','Post an offer'), icon:FilePlus2 },
  { to:'/profile/kyc', name:t('Проверка профиля · KYC','Profile verification · KYC'), icon:BadgeCheck },
  ...(!me.value?.isDemo ? [
    { to:'/receive', name:t('Получить ETH · QR-код','Receive ETH · QR code'), icon:ArrowDownLeft },
    { to:'/send', name:t('Отправить актив','Send an asset'), icon:ArrowUpRight }
  ] : []),
  ...(me.value?.role === 'ADMIN' ? [
    { to:'/admin/users', name:t('Пользователи','Users'), icon:Users },
    { to:'/admin/kyc', name:t('Проверки KYC','KYC reviews'), icon:BadgeCheck },
    { to:'/admin/risk', name:t('Метки риска','Risk labels'), icon:Settings },
    { to:'/admin/audit', name:t('Журнал аудита','Audit log'), icon:List },
    { to:'/p2p/withdrawals-admin', name:t('Заявки на вывод','Withdrawal requests'), icon:WalletCards }
  ] : []),
])
const results = computed(() => {
  const clean = (s:string) => s.toLowerCase().replaceAll('ё','е')
  return all.value.filter(item => clean(item.name + ' ' + item.to).includes(clean(query.value.trim())))
})
watch(query, () => { selected.value = 0 })
function open() {
  query.value = ''
  selected.value = 0
  dialog.value?.showModal()
  input.value?.focus()
}
function key(event:KeyboardEvent) {
  if (event.defaultPrevented || event.isComposing || event.altKey || event.ctrlKey || event.metaKey ||
      document.querySelector('dialog[open]') || (event.target as Element)?.closest('input,textarea,select,[contenteditable]')) return
  if (event.key === '/' || event.code === 'Slash') {
    event.preventDefault()
    open()
  }
}
function step(n:number) {
  const count = results.value.length
  if (!count) return
  selected.value = (selected.value + n + count) % count
  dialog.value?.querySelector('#page-' + selected.value)?.scrollIntoView({block:'nearest'})
}
function choose(index:number) {
  const page = results.value[index]
  if (!page) return
  dialog.value?.close()
  router.push(page.to)
}
onMounted(() => window.addEventListener('keydown', key))
onUnmounted(() => window.removeEventListener('keydown', key))
</script>
<template>
  <button class="quick" :aria-label="t('Поиск по разделам','Find a page')" aria-keyshortcuts="/" @click="open">
    <Search :size="17"/><span>{{ t('Найти раздел', 'Find a page') }}</span><kbd>/</kbd>
  </button>
  <dialog ref="dialog" class="panel palette" :aria-label="t('Разделы','Pages')">
    <div class="row">
      <Search :size="18"/>
      <input type="search" v-model="query" autofocus :aria-label="t('Раздел','Page')" :placeholder="t('Название раздела', 'Page name')"
        role="combobox" aria-controls="page-options" aria-expanded="true" :aria-activedescendant="results.length ? 'page-'+selected : undefined"
        @keydown.up.prevent="step(-1)" @keydown.down.prevent="step(1)" @keydown.enter.prevent="choose(selected)"/>
      <button class="icon-btn" @click="dialog?.close()" :aria-label="t('Закрыть','Close')"><X :size="17"/></button>
    </div>
    <div id="page-options" role="listbox">
      <button v-for="(page,index) in results" :id="'page-'+index" :key="page.to" role="option" :aria-selected="selected===index" @click="choose(index)">
        <component :is="page.icon" :size="17"/>{{ page.name }}<CornerDownLeft v-if="selected===index" :size="15"/>
      </button>
      <p v-if="!results.length" class="muted">{{ t('Разделов не найдено','No pages found') }}</p>
    </div>
  </dialog>
</template>
<style scoped>
.quick {display:flex; align-items:center; gap:9px; height:36px; border:1px solid var(--line); border-radius:12px; color:var(--muted); padding:0 12px; width:clamp(170px,20vw,270px); font-size:13px}
.quick:hover {background:var(--hover)}
kbd {margin-left:auto; font:12px var(--mono); border:1px solid var(--line); border-radius:5px; padding:0 5px}
.palette {padding:14px; width:min(520px,94vw); margin-top:min(18vh,130px)}
.palette .row {gap:6px; padding:0 5px}
.palette input {flex:1; padding-inline:6px; border:none; box-shadow:none}
#page-options {overflow:auto; max-height:54dvh; border-top:1px solid var(--line); margin-top:8px; padding-top:8px}
#page-options button {display:flex; align-items:center; gap:13px; width:100%; min-height:42px; border-radius:10px; padding:10px; text-align:left}
#page-options button[aria-selected=true] {color:var(--green); background:var(--soft)}
#page-options button:hover {background:var(--hover)}
#page-options button svg:nth-child(2) {margin-left:auto}
#page-options p {padding:12px}
@media(max-width:760px) {
  .quick {justify-content:center; width:32px; border:none; padding:0}
  .quick span,.quick kbd {display:none}
}
@media(max-width:600px) {
  .quick {margin-left:auto}
}
@media(max-width:355px) {
  .quick {width:24px}
}
</style>
