<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ArrowRight, Plus, Hourglass, RotateCw, ShieldCheck, Wallet } from 'lucide-vue-next'
import { api, me, t } from '../api'
import { canArbitrate, errorText, eth, openDeal, timeLeft, useList, type Deal, type Funds } from './trading'
import Offers from './Offers.vue'
import CreateOffer from './CreateOffer.vue'
import Deals from './Deals.vue'
import Room from './Room.vue'
import FundsView from './FundsView.vue'
import FundingRequests from './FundingRequests.vue'
import Trader from './Trader.vue'
import PaymentDetails from './PaymentDetails.vue'
import './market.css'

const route = useRoute()
const page = computed(() => route.path.split('/')[2] || '')
const room = computed(() => page.value === 'deals' && route.path.split('/')[3])
const trader = computed(() => page.value === 'trader' && route.path.split('/')[3])
const funds = ref<Funds>()
const {items:deals, loading, error:dealsError, more, extending, loadMore, reload} = useList<Deal>(() => '/p2p/deals')
const active = computed(() => deals.value.filter(openDeal))
const urgent = computed(() => active.value.filter(d => d.status === 'ESCROW_LOCKED')
  .sort((a,b) => Date.parse(a.paymentDeadlineAt)-Date.parse(b.paymentDeadlineAt))[0])
const error = ref('')
const now = ref(Date.now())
let version = 0
async function syncFunds() {
  const current = ++version
  try {
    const balance = await api<Funds>('/funds')
    if (version === current) {
      funds.value = balance
      error.value = ''
    }
  } catch (e) {
    if (version === current) error.value = errorText(e)
  }
}
function refresh() { void syncFunds(); void reload(true) }
void syncFunds()
watch(() => route.path, refresh)
const tick = setInterval(() => { now.value = Date.now() }, 1000)
const sync = setInterval(() => { if (!document.hidden && !room.value) void syncFunds() }, 20000)
onBeforeUnmount(() => { clearInterval(tick); clearInterval(sync) })
</script>

<template>
  <div class="p-trading p-flow">
    <div v-if="error || dealsError" role="alert" class="p-bad p-between">
      {{ error || dealsError }} <button class="p-btn" @click="refresh"><RotateCw />{{ t('Повторить','Retry') }}</button>
    </div>
    <RouterLink v-if="urgent && !page" class="p-alert p-between" :to="'/p2p/deals/' + urgent.dealId">
      <Hourglass />
      <strong>{{ t('Ожидает оплаты','Awaiting payment') }} · P2P-{{ urgent.dealNumber }}</strong>
      <span>{{ eth(urgent.amount) }}</span>
      <b class="p-num">{{ timeLeft(urgent.paymentDeadlineAt, now) }}</b><ArrowRight />
    </RouterLink>
    <div v-if="!room" class="p-between p-header">
      <nav class="p-tabs" :aria-label="t('Разделы P2P','P2P sections')">
        <RouterLink to="/p2p">{{ t('Маркетплейс','Marketplace') }}</RouterLink>
        <RouterLink to="/p2p/deals">{{ t('Мои сделки','My deals') }} <b v-if="active.length">{{ active.length }}</b></RouterLink>
        <RouterLink to="/p2p/offers">{{ t('Мои объявления','My offers') }}</RouterLink>
        <RouterLink to="/p2p/payment-details">{{ t('Реквизиты','Payment details') }}</RouterLink>
        <RouterLink to="/p2p/transfer">{{ t('Счёт P2P','P2P account') }}</RouterLink>
        <RouterLink v-if="canArbitrate" to="/p2p/arbitration">{{ t('Арбитраж','Arbitration') }}</RouterLink>
      </nav>
      <RouterLink v-if="page !== 'new'" class="p-btn" to="/p2p/new"><Plus />{{ t('Разместить объявление','Post an offer') }}</RouterLink>
    </div>
    <div v-if="!['transfer','withdraw','withdrawals-admin','deposit','deposits-admin'].includes(page) && !room" class="p-between p-note">
      <span class="p-row"><ShieldCheck />{{ t('Учебный рынок. Используйте только тестовые реквизиты и условную оплату.', 'Practice market. Use simulated payments and test details only.') }}</span>
      <RouterLink v-if="funds" to="/p2p/transfer" class="p-row p-link"><Wallet />{{ eth(funds.available) }}<ArrowRight /></RouterLink>
    </div>
    <Room v-if="room" :key="room" :id="room" :now="now" @changed="refresh"/>
    <Trader v-else-if="trader" :key="trader" :id="trader"/>
    <PaymentDetails v-else-if="page === 'payment-details'"/>
    <FundingRequests v-else-if="['withdraw','deposit'].includes(page) || (['withdrawals-admin','deposits-admin'].includes(page) && me?.role === 'ADMIN')" :key="page"
      :deposit="page.startsWith('deposit')" :admin="page.endsWith('-admin')" :funds="funds" @changed="refresh" />
    <FundsView v-else-if="page === 'transfer'" :funds="funds" @changed="refresh"/>
    <CreateOffer v-else-if="page === 'new' || page === 'edit'" :key="route.path" :funds="funds" :offer-id="page==='edit'?route.path.split('/')[3]:undefined"/>
    <Deals v-else-if="page === 'deals' || (page === 'arbitration' && canArbitrate)" :key="page"
      :arbitration="page === 'arbitration'" :deals="deals" :loading="loading" :now="now" @refresh="refresh"/>
    <Offers v-else :key="page" :mine="page === 'offers'" :funds="funds" />
    <button v-if="!room && page==='deals' && more" class="p-btn" :disabled="extending" @click="loadMore">{{ t('Показать ещё','Load more') }}</button>
  </div>
</template>
