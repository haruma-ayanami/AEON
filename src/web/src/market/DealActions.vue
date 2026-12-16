<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { CheckCircle, Flag, ThumbsDown, ThumbsUp } from 'lucide-vue-next'
import { me, notify, post, t } from '../api'
import { canArbitrate, errorText, eth, isBuyer, isSeller, openDeal, rub, type DealRoom, type Rating, type Resolution } from './trading'
import Modal from './Modal.vue'
import Totp from './Totp.vue'

const props = defineProps<{ deal:DealRoom; expired:boolean }>()
const emit = defineEmits<{ refresh:[] }>()
const router = useRouter()
const buyer = computed(() => isBuyer(props.deal))
const seller = computed(() => isSeller(props.deal))
const participant = computed(() => buyer.value || seller.value)
const feedback = computed(() => props.deal.feedback.find(f => f.authorId === me.value?.userId))
const action = ref<''|'paid'|'cancel'|'release'|'dispute'|'resolve'|'feedback'>('')
const note = ref('')
const code = ref('')
const error = ref('')
const busy = ref(false)
const resolution = ref<Resolution>('RELEASE_TO_BUYER')
const rating = ref<Rating>('POSITIVE')
const titles = computed(() => ({
  paid:t('Подтвердить учебную оплату','Confirm practice payment'),
  cancel:t('Отменить сделку?','Cancel deal?'),
  release:t('Выпустить ETH из эскроу?','Release ETH from escrow?'),
  dispute:t('Открыть спор','Open a dispute'),
  resolve:t('Решение по спору','Dispute resolution'),
  feedback:t('Оставить отзыв','Leave feedback')
}))
watch(action, () => { error.value = ''; note.value = ''; code.value = '' })
watch(() => props.deal.status, () => { if (!busy.value) action.value = '' })
async function submit() {
  const operation = action.value
  if (!operation || busy.value) return
  const body = operation === 'resolve' ? {resolution:resolution.value,comment:note.value.trim()} :
    operation === 'dispute' ? {description:note.value.trim()} :
    operation === 'feedback' ? {rating:rating.value,comment:note.value.trim()} :
    operation === 'release' && me.value?.twoFactorEnabled ? {code:code.value} : {}
  busy.value = true
  error.value = ''
  try {
    await post('/p2p/deals/' + props.deal.dealId + '/' + operation, body)
    action.value = ''
    if (operation === 'resolve') {
      notify(t('Спор разрешён','Dispute resolved'))
      await router.push('/p2p/arbitration')
    } else {
      emit('refresh')
      notify(operation === 'feedback' ? t('Отзыв опубликован','Feedback posted') : t('Статус изменён','Status updated'))
    }
  } catch (e) { error.value = errorText(e) }
  finally { busy.value = false }
}
</script>
<template>
  <div v-if="deal.status === 'ESCROW_LOCKED' && buyer" class="p-row">
    <button class="p-btn p-primary" :disabled="expired" @click="action='paid'"><CheckCircle />{{ t('Я оплатил','I paid') }}</button>
    <button class="p-btn" @click="action='cancel'">{{ t('Отменить сделку','Cancel deal') }}</button>
  </div>
  <div v-if="participant && (deal.status === 'PAYMENT_SENT' || (deal.status === 'ESCROW_LOCKED' && !expired))" class="p-row">
    <button v-if="seller && deal.status === 'PAYMENT_SENT'" class="p-btn p-primary" @click="action='release'">{{ t('Подтвердить получение и выпустить ETH','Confirm receipt and release ETH') }}</button>
    <button class="p-btn p-danger" @click="action='dispute'"><Flag/>{{ t('Открыть спор','Open dispute') }}</button>
  </div>
  <button v-if="deal.status === 'DISPUTE' && !participant && canArbitrate" class="p-btn p-primary" @click="action='resolve'">{{ t('Принять решение','Resolve dispute') }}</button>
  <div v-if="!openDeal(deal) && participant" class="p-flow">
    <div v-for="(item,index) in deal.feedback" :key="index" class="p-muted-box">
      <b class="p-row"><ThumbsUp v-if="item.rating==='POSITIVE'" class="p-green"/><ThumbsDown v-else class="p-red"/>
        {{ item.authorId === me?.userId ? t('Ваш отзыв','Your feedback') : t('Отзыв контрагента','Feedback from your counterparty') }}</b>
      <p v-if="item.comment" class="p-text">{{ item.comment }}</p>
    </div>
    <button v-if="!feedback" class="p-btn" @click="action='feedback'">{{ t('Оставить отзыв','Leave feedback') }}</button>
  </div>
  <Modal v-if="action" :title="titles[action]" :busy="busy" @close="action = ''">
    <form class="p-flow" @submit.prevent="submit">
      <div class="p-between"><strong>{{ eth(deal.amount) }}</strong><b>{{ rub(deal.fiatAmount) }}</b></div>
      <p v-if="action==='paid'">{{ t('Отметьте условную оплату. Переводить настоящие деньги не нужно. После подтверждения отменить сделку самостоятельно нельзя.', 'Mark the simulated payment. Do not send real money. You cannot cancel the deal yourself after confirming.') }}</p>
      <p v-else-if="action==='cancel'">{{ t('Средства вернутся продавцу. Отменяйте сделку, только если не отметили оплату.', 'Funds will be returned to the seller. Cancel only if payment has not been marked.') }}</p>
      <p v-else-if="action==='release'">{{ t('Подтвердите получение условной оплаты. ETH будут перечислены покупателю. Это действие нельзя отменить.', 'Confirm receipt of the simulated payment. The buyer will receive the ETH. This cannot be undone.') }}</p>
      <div v-if="action==='feedback'" class="p-switch">
        <button type="button" :aria-pressed="rating === 'POSITIVE'" @click="rating='POSITIVE'"><ThumbsUp/>{{ t('Хорошо','Positive') }}</button>
        <button type="button" :aria-pressed="rating === 'NEGATIVE'" @click="rating='NEGATIVE'"><ThumbsDown/>{{ t('Плохо','Negative') }}</button>
      </div>
      <label v-if="action==='resolve'" class="p-field">{{ t('Кому перечислить ETH','Escrow recipient') }}
        <select v-model="resolution">
          <option value="RELEASE_TO_BUYER">{{ t('Покупатель','Buyer') }} · @{{ deal.buyerNickname }}</option>
          <option value="REFUND_TO_SELLER">{{ t('Продавец','Seller') }} · @{{ deal.sellerNickname }}</option>
        </select>
      </label>
      <label v-if="['resolve','feedback','dispute'].includes(action)" class="p-field">
        {{ action==='resolve' ? t('Обоснование решения','Reason for decision') : action==='dispute' ? t('Опишите, что произошло','Describe what happened') : t('Комментарий (необязательно)','Comment (optional)') }}
        <textarea v-model.trim="note" :required="action!=='feedback'" :maxlength="action==='feedback' ? 500 : action==='resolve' ? 2000 : 4000"></textarea>
      </label>
      <Totp v-if="action==='release'" v-model="code"/>
      <div v-if="error" class="p-bad" role="alert">{{ error }}</div>
      <button class="p-btn" :class="['cancel','dispute'].includes(action) ? 'p-danger' : 'p-primary'"
        :disabled="busy || (action === 'paid' && expired) || (['resolve','dispute'].includes(action) && !note.trim())">
        {{ action==='feedback' ? t('Опубликовать','Publish') : t('Подтвердить','Confirm') }}
      </button>
    </form>
  </Modal>
</template>
