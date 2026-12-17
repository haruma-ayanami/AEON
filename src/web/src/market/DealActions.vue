<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { CheckCircle, Flag, ThumbsDown, ThumbsUp } from 'lucide-vue-next'
import { me, notify, post } from '../api'
import { t } from '../i18n'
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
  paid:t('confirmPracticePayment'),
  cancel:t('cancelDeal'),
  release:t('releaseEthFromEscrow'),
  dispute:t('openADispute'),
  resolve:t('disputeResolution'),
  feedback:t('leaveFeedback')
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
      notify(t('disputeResolved'))
      await router.push('/p2p/arbitration')
    } else {
      emit('refresh')
      notify(operation === 'feedback' ? t('feedbackPosted') : t('statusUpdated'))
    }
  } catch (e) { error.value = errorText(e) }
  finally { busy.value = false }
}
</script>
<template>
  <div v-if="deal.status === 'ESCROW_LOCKED' && buyer" class="p-row">
    <button class="p-btn p-primary" :disabled="expired" @click="action='paid'"><CheckCircle />{{ t('iPaid') }}</button>
    <button class="p-btn" @click="action='cancel'">{{ t('cancelDeal2') }}</button>
  </div>
  <div v-if="participant && (deal.status === 'PAYMENT_SENT' || (deal.status === 'ESCROW_LOCKED' && !expired))" class="p-row">
    <button v-if="seller && deal.status === 'PAYMENT_SENT'" class="p-btn p-primary" @click="action='release'">{{ t('confirmReceiptAndReleaseEth') }}</button>
    <button class="p-btn p-danger" @click="action='dispute'"><Flag/>{{ t('openDispute') }}</button>
  </div>
  <button v-if="deal.status === 'DISPUTE' && !participant && canArbitrate" class="p-btn p-primary" @click="action='resolve'">{{ t('resolveDispute') }}</button>
  <div v-if="!openDeal(deal) && participant" class="p-flow">
    <div v-for="(item,index) in deal.feedback" :key="index" class="p-muted-box">
      <b class="p-row"><ThumbsUp v-if="item.rating==='POSITIVE'" class="p-green"/><ThumbsDown v-else class="p-red"/>
        {{ item.authorId === me?.userId ? t('yourFeedback') : t('feedbackFromYourCounterparty') }}</b>
      <p v-if="item.comment" class="p-text">{{ item.comment }}</p>
    </div>
    <button v-if="!feedback" class="p-btn" @click="action='feedback'">{{ t('leaveFeedback') }}</button>
  </div>
  <Modal v-if="action" :title="titles[action]" :busy="busy" @close="action = ''">
    <form class="p-flow" @submit.prevent="submit">
      <div class="p-between"><strong>{{ eth(deal.amount) }}</strong><b>{{ rub(deal.fiatAmount) }}</b></div>
      <p v-if="action==='paid'">{{ t('markTheSimulatedPaymentDoNotSendRealMoney') }}</p>
      <p v-else-if="action==='cancel'">{{ t('fundsWillBeReturnedToTheSellerCancelOnly') }}</p>
      <p v-else-if="action==='release'">{{ t('confirmReceiptOfTheSimulatedPaymentTheBuyerWill') }}</p>
      <div v-if="action==='feedback'" class="p-switch">
        <button type="button" :aria-pressed="rating === 'POSITIVE'" @click="rating='POSITIVE'"><ThumbsUp/>{{ t('positive') }}</button>
        <button type="button" :aria-pressed="rating === 'NEGATIVE'" @click="rating='NEGATIVE'"><ThumbsDown/>{{ t('negative') }}</button>
      </div>
      <label v-if="action==='resolve'" class="p-field">{{ t('escrowRecipient') }}
        <select v-model="resolution">
          <option value="RELEASE_TO_BUYER">{{ t('buyer') }} · @{{ deal.buyerNickname }}</option>
          <option value="REFUND_TO_SELLER">{{ t('seller') }} · @{{ deal.sellerNickname }}</option>
        </select>
      </label>
      <label v-if="['resolve','feedback','dispute'].includes(action)" class="p-field">
        {{ action==='resolve' ? t('reasonForDecision') : action==='dispute' ? t('describeWhatHappened') : t('commentOptional') }}
        <textarea v-model.trim="note" :required="action!=='feedback'" :maxlength="action==='feedback' ? 500 : action==='resolve' ? 2000 : 4000"></textarea>
      </label>
      <Totp v-if="action==='release'" v-model="code"/>
      <div v-if="error" class="p-bad" role="alert">{{ error }}</div>
      <button class="p-btn" :class="['cancel','dispute'].includes(action) ? 'p-danger' : 'p-primary'"
        :disabled="busy || (action === 'paid' && expired) || (['resolve','dispute'].includes(action) && !note.trim())">
        {{ action==='feedback' ? t('publish') : t('confirm') }}
      </button>
    </form>
  </Modal>
</template>
