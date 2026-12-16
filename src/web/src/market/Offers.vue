<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRouter } from 'vue-router'
import { Clock3, CircleX, Pause, Play, SearchX, RotateCw, ShieldCheck, ThumbsUp, ThumbsDown } from 'lucide-vue-next'
import { me, notify, post, t } from '../api'
import { eth, errorText, idempotentAction, methods, quote, rub, states, useList, type Funds, type Offer, type OfferStatus, type Side } from './trading'
import Modal from './Modal.vue'
import PaymentDetails from './PaymentDetails.vue'

const props = defineProps<{mine:boolean; funds?:Funds}>()
const router = useRouter()
const side = ref<Side>('BUY')
const method = ref('')
const verified = ref(false)
const fiat = ref<number|''>('')
const sort = ref(props.mine ? 'recent' : 'price')
const {items, error, loading, reload, more, extending, loadMore} = useList<Offer>(() => {
  const params = new URLSearchParams()
  if (props.mine) params.set('mine','true')
  else params.set('side',side.value === 'BUY' ? 'SELL' : 'BUY')
  if (method.value) params.set('method',method.value)
  if (verified.value) params.set('minKyc','1')
  if (fiat.value && fiat.value > 0) params.set('fiatAmount', String(fiat.value))
  return '/p2p/offers?' + params
})
const offers = computed(() => [...items.value].sort((a,b) => sort.value === 'recent'
  ? Date.parse(b.createdAt)-Date.parse(a.createdAt)
  : sort.value === 'time' ? a.paymentWindowMin - b.paymentWindowMin
  : (side.value === 'BUY' ? 1 : -1)*(a.price - b.price)))
const selected = ref<Offer>()
const closing = ref<Offer>()
const details = ref('')
const amount = ref<number|''>('')
const pending = ref(false)
const warning = ref('')
const openOrder = idempotentAction<{dealId:string}>()
const fiatOrder = computed(() => quote(Number(amount.value), selected.value?.price || 0))
const tooMuch = computed(() => selected.value?.side === 'BUY' && Number(amount.value) > (props.funds?.available ?? 0))
const withinLimits = computed(() => selected.value && Number(amount.value) > 0 && !tooMuch.value &&
  Number(amount.value) <= selected.value.availableAmount && fiatOrder.value >= selected.value.minOrderFiat &&
  fiatOrder.value <= selected.value.maxOrderFiat)
function choose(offer:Offer) {
  warning.value = ''
  details.value = ''
  amount.value = fiat.value ? Number((fiat.value / offer.price).toFixed(8)) : ''
  selected.value = offer
}
function maxAmount(offer:Offer) {
  return Math.min(offer.availableAmount, Math.floor(offer.maxOrderFiat / offer.price * 1e8)/1e8,
    offer.side === 'BUY' ? props.funds?.available ?? 0 : Infinity)
}
async function trade() {
  const offer = selected.value
  if (!offer || pending.value || !withinLimits.value) return
  warning.value = ''
  pending.value = true
  try {
    const {dealId} = await openOrder('/p2p/deals', {offerId:offer.offerId, amount:Number(amount.value),
      details:offer.side === 'BUY' ? details.value.trim() : null})
    await router.push('/p2p/deals/' + dealId)
  } catch (e) { warning.value = errorText(e) }
  finally { pending.value = false }
}
async function status(offer:Offer, next:OfferStatus) {
  if (pending.value) return
  pending.value = true
  try {
    await post('/p2p/offers/' + offer.offerId + '/status', {status:next})
    closing.value = undefined
    notify(states.value[next])
    await reload(true)
  } catch (e) { if (closing.value) warning.value = errorText(e); else notify(errorText(e), true) }
  finally { pending.value = false }
}
</script>

<template>
  <div class="p-flow">
    <section class="p-box p-filters">
      <div v-if="!mine" class="p-switch">
        <button :aria-pressed="side === 'BUY'" @click="side = 'BUY'">{{ t('Купить','Buy') }}</button>
        <button :aria-pressed="side === 'SELL'" @click="side = 'SELL'">{{ t('Продать','Sell') }}</button>
      </div>
      <label class="p-field">{{ t('Сумма','Amount') }}
        <span class="p-input"><input v-model.number="fiat" min="0" step="0.01" type="number" inputmode="decimal" :placeholder="t('Любая','Any')" />₽ RUB</span>
      </label>
      <label class="p-field">{{ t('Способ оплаты','Payment method') }}
        <select v-model="method"><option value="">{{ t('Все способы','All methods') }}</option>
          <option v-for="(label,key) in methods" :key="key" :value="key">{{ label }}</option></select>
      </label>
      <label class="p-field">{{ t('Сортировка','Sort by') }}
        <select v-model="sort">
          <option value="price">{{ mine ? t('По цене','Price') : t('Лучший курс','Best rate') }}</option>
          <option value="time">{{ t('Быстрая оплата','Fast payment') }}</option>
          <option value="recent">{{ t('Сначала новые','Newest') }}</option>
        </select>
      </label>
      <button class="p-icon" :aria-label="t('Обновить','Refresh')" @click="reload()"><RotateCw /></button>
      <label v-if="!mine" class="p-row p-note"><input type="checkbox" v-model="verified" />{{ t('Только верифицированные','Verified only') }}</label>
    </section>
    <div v-if="error" class="p-bad" role="alert">{{ error }}</div>
    <div v-if="loading" class="p-loading"></div>
    <div v-else-if="!offers.length && !error" class="p-box p-empty">
      <SearchX />
      <h2>{{ mine && !method && !fiat ? t('У вас пока нет объявлений','You have no offers yet') :
        t('По этим условиям объявлений нет','No offers match your search') }}</h2>
      <span>{{ t('Попробуйте другие условия или предложите свой курс.', 'Try different terms or post your own rate.') }}</span>
      <div class="p-row">
        <button v-if="method || fiat || verified" class="p-btn" @click="method = ''; fiat = ''; verified = false">{{ t('Сбросить фильтры','Clear filters') }}</button>
        <RouterLink class="p-btn p-primary" to="/p2p/new">{{ t('Создать объявление','Create an offer') }}</RouterLink>
      </div>
    </div>
    <div v-else-if="offers.length" class="p-box p-offers">
      <div class="p-offer p-caption">
        <span>{{ mine ? t('Направление','Side') : side === 'BUY' ? t('Продавец','Seller') : t('Покупатель','Buyer') }}</span>
        <span>{{ t('Курс за 1 ETH','Rate per ETH') }}</span><span>{{ t('Доступно · лимиты','Available · limits') }}</span>
        <span>{{ t('Оплата','Payment') }}</span><span>{{ t('Время','Time') }}</span>
      </div>
      <article v-for="o in offers" :key="o.offerId" class="p-offer">
        <div v-if="mine"><b>{{ o.side === 'SELL' ? t('Продаю','Selling') : t('Покупаю','Buying') }}</b>
          <small><span class="p-tag" :data-state="o.status">{{ states[o.status] }}</span></small></div>
        <RouterLink v-else class="p-person" :to="'/p2p/trader/' + o.ownerId">
          <span class="p-avatar">{{ o.nickname.slice(0,2).toUpperCase() }}</span>
          <div><b>{{ o.nickname }}</b> <ShieldCheck v-if="o.kycLevel" class="p-green" :aria-label="t('Верифицирован','Verified')" />
            <small v-if="o.positive + o.negative"><ThumbsUp /> {{ o.positive }} &nbsp; <ThumbsDown /> {{ o.negative }}</small>
            <small v-else>{{ t('Без отзывов','No reviews') }}</small></div>
        </RouterLink>
        <strong class="p-num">{{ rub(o.price) }}</strong>
        <div><b class="p-num">{{ eth(o.availableAmount) }}</b><small>{{ rub(o.minOrderFiat) }} – {{ rub(o.maxOrderFiat) }}</small></div>
        <span class="p-method">{{ methods[o.method] }}</span>
        <span class="p-time"><Clock3 /> {{ o.paymentWindowMin }} {{ t('мин','min') }}</span>
        <div v-if="mine" class="p-row p-actions">
          <RouterLink v-if="['ACTIVE','PAUSED'].includes(o.status)" class="p-btn" :to="'/p2p/edit/'+o.offerId">{{t('Изменить','Edit')}}</RouterLink>
          <template v-if="['ACTIVE','PAUSED'].includes(o.status)">
            <button class="p-icon" :disabled="pending" :title="o.status === 'ACTIVE' ? t('Приостановить','Pause') : t('Возобновить','Resume')"
              @click="status(o,o.status === 'ACTIVE' ? 'PAUSED' : 'ACTIVE')"><Pause v-if="o.status === 'ACTIVE'" /><Play v-else /></button>
            <button class="p-icon p-red" :disabled="pending" :title="t('Закрыть объявление','Close offer')" @click="closing = o; warning = ''"><CircleX /></button>
          </template>
        </div>
        <RouterLink v-else-if="o.ownerId === me?.userId" to="/p2p/offers" class="p-btn">{{ t('Моё','Mine') }}</RouterLink>
        <button v-else class="p-btn p-primary" :disabled="o.availableAmount <= 0" @click="choose(o)">{{ o.side === 'SELL' ? t('Купить','Buy') : t('Продать','Sell') }}</button>
        <details v-if="o.terms" class="p-full p-note"><summary>{{ t('Условия','Terms') }}</summary><p class="p-text">{{ o.terms }}</p></details>
      </article>
    </div>
    <button v-if="more" class="p-btn" :disabled="extending" @click="loadMore">{{ t('Показать ещё','Load more') }}</button>
  </div>
  <Modal v-if="selected" :title="selected.side === 'SELL' ? t('Купить ETH','Buy ETH') : t('Продать ETH','Sell ETH')" :busy="pending" @close="selected = undefined">
    <form class="p-flow" @submit.prevent="trade">
      <div class="p-between"><b>@{{ selected.nickname }}</b><b>{{ rub(selected.price) }} / ETH</b></div>
      <div class="p-note p-row"><Clock3 />{{ selected.paymentWindowMin }} {{ t('мин','min') }} · {{ methods[selected.method] }}</div>
      <p v-if="selected.terms" class="p-text">{{ selected.terms }}</p>
      <label class="p-field">{{ t('Объём сделки','Trade amount') }}
        <span class="p-input"><input v-model.number="amount" type="number" inputmode="decimal" min="0.00000001" step="0.00000001"
          :max="selected.availableAmount" placeholder="0.00" required/>
          <button type="button" class="p-link" @click="amount = maxAmount(selected)">{{ t('Макс.','Max') }}</button> ETH</span>
      </label>
      <div class="p-between"><span>{{ selected.side === 'SELL' ? t('К оплате','To pay') : t('К получению','To receive') }}</span>
        <strong class="p-num">{{ rub(fiatOrder) }}</strong></div>
      <span class="p-note" :class="{'p-red': amount && !withinLimits}">{{ t('Лимиты','Limits') }} · {{ rub(selected.minOrderFiat) }} – {{ rub(selected.maxOrderFiat) }}</span>
      <PaymentDetails v-if="selected.side === 'BUY'" v-model="details" :method="selected.method"/>
      <div v-if="tooMuch" class="p-bad">{{ t('Недостаточно средств на счёте P2P','Insufficient P2P balance') }}</div>
      <div class="p-note p-row"><ShieldCheck />{{ t('ETH продавца блокируются в эскроу. Реальный платёж не требуется.', 'Seller’s ETH will be held in escrow. No real payment is required.') }}</div>
      <div v-if="warning" class="p-bad" role="alert">{{ warning }}</div>
      <button class="p-btn p-primary" :disabled="pending || !withinLimits || (selected.side === 'BUY' && !details)">{{ t('Открыть сделку','Open deal') }}</button>
    </form>
  </Modal>
  <Modal v-if="closing" :title="t('Закрыть объявление?','Close offer?')" :busy="pending" @close="closing = undefined">
    <p>{{ eth(closing.availableAmount) }} · {{ rub(closing.price) }} / ETH</p>
    <p>{{ t('Повторно опубликовать его не получится. Для временного скрытия используйте паузу.', 'A closed offer cannot be reopened. Pause it instead to hide it temporarily.') }}</p>
    <div v-if="warning" class="p-bad" role="alert">{{ warning }}</div>
    <button class="p-btn p-danger" :disabled="pending" @click="status(closing, 'CLOSED')">{{ t('Закрыть объявление','Close offer') }}</button>
  </Modal>
</template>
