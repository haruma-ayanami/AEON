<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowRight, MessagesSquare, RotateCw, Search } from 'lucide-vue-next'
import { t } from '../api'
import { date, eth, isBuyer, methods, openDeal, rub, states, timeLeft, useList, type Deal } from './trading'

const props = defineProps<{ arbitration:boolean; deals:Deal[]; loading:boolean; now:number }>()
defineEmits<{ refresh:[] }>()
const queue = props.arbitration ? useList<Deal>(() => '/p2p/disputes') : null
const selected = ref('all')
const filter = ref('')
const items = computed(() => (queue?.items.value ?? props.deals).filter(d =>
  (selected.value === 'all' || (selected.value === 'open' ? openDeal(d) : !openDeal(d))) &&
  ('p2p-' + d.dealNumber + ' ' + d.buyerNickname + ' ' + d.sellerNickname).toLowerCase().includes(filter.value.trim().toLowerCase())
))
const loadingList = computed(() => queue?.loading.value ?? props.loading)
</script>

<template>
  <section class="p-box p-flow">
    <div class="p-between">
      <h2 v-if="arbitration">{{ t('Открытые споры','Open disputes') }}</h2>
      <div v-else class="p-switch">
        <button v-for="(label, name) in {all:t('Все','All'), open:t('Активные','Active'), closed:t('Архив','History')}"
          :key="name" :aria-pressed="selected === name" @click="selected = name">{{ label }}</button>
      </div>
      <label class="p-input p-search"><Search /><input v-model="filter" :placeholder="t('Номер или никнейм','Number or nickname')" type="search" /></label>
      <button class="p-icon" :aria-label="t('Обновить','Refresh')" @click="queue ? queue.reload() : $emit('refresh')"><RotateCw /></button>
    </div>
    <div v-if="queue?.error.value" class="p-bad" role="alert">{{ queue.error.value }}</div>
    <div v-if="loadingList" class="p-loading"></div>
    <div v-else-if="!items.length" class="p-empty">
      <MessagesSquare />
      <h3>{{ filter || selected !== 'all' ? t('Совпадений нет','No matches') :
        arbitration ? t('Открытых споров нет','No open disputes') : t('У вас пока нет сделок','No deals yet') }}</h3>
      <RouterLink v-if="!arbitration" class="p-btn" to="/p2p">{{ t('К объявлениям','Browse offers') }}</RouterLink>
    </div>
    <div v-else>
      <RouterLink v-for="d in items" :key="d.dealId" :to="'/p2p/deals/'+d.dealId" class="p-deal-row">
        <div><b>P2P-{{ d.dealNumber }}</b><small>{{ date(d.createdAt) }}</small></div>
        <div><b>{{ arbitration ? d.buyerNickname + ' ↔ ' + d.sellerNickname : isBuyer(d) ? d.sellerNickname : d.buyerNickname }}</b>
          <small>{{ methods[d.method] }}</small></div>
        <div><b class="p-num">{{ eth(d.amount) }}</b>
          <small>{{ arbitration ? '' : isBuyer(d) ? t('Покупка','Buy') : t('Продажа','Sell') }} {{ rub(d.fiatAmount) }}</small></div>
        <div><span class="p-tag" :data-state="d.status">{{ states[d.status] }}</span>
          <small v-if="d.status === 'ESCROW_LOCKED'" class="p-num">{{ timeLeft(d.paymentDeadlineAt, now) }}</small></div>
        <ArrowRight />
      </RouterLink>
    </div>
    <button v-if="queue?.more.value" class="p-btn" :disabled="queue.extending.value" @click="queue.loadMore()">{{ t('Показать ещё','Load more') }}</button>
  </section>
</template>
