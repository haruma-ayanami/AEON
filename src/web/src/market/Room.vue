<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ArrowLeft, ChevronRight, Clock3, Download, MessagesSquare, Paperclip, RotateCw, Send, ShieldCheck, X } from 'lucide-vue-next'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { accessToken, api, me } from '../api'
import { t } from '../i18n'
import { clock, date, errorText, eth, idempotentAction, isBuyer, isSeller, methods, openDeal, rub, states, timeLeft, type DealRoom } from './trading'
import DealActions from './DealActions.vue'
import { evidenceFileSchema } from '../validation'

const props = defineProps<{ id:string; now:number }>()
const emit = defineEmits<{changed:[]}>()
const deal = ref<DealRoom>()
const error = ref('')
const chatError = ref('')
const sending = ref(false)
const chat = ref<HTMLDivElement>()
const draft = ref('')
const picker = ref<HTMLInputElement>()
const attachment = ref<File>()
let uploadId = ''
const online = ref(false)
const path = '/p2p/deals/' + encodeURIComponent(props.id)
const isParticipant = computed(() => !!deal.value && (isBuyer(deal.value) || isSeller(deal.value)))
const deadline = computed(() => deal.value?.status === 'ESCROW_LOCKED' ? Date.parse(deal.value.paymentDeadlineAt) : Infinity)
const expired = computed(() => props.now >= deadline.value)
const statusText = computed(() => {
  const d = deal.value
  if (!d) return ''
  switch (d.status) {
    case 'ESCROW_LOCKED': return expired.value ? t('timeExpiredCheckingDealStatus') :
      isBuyer(d) ? t('markThePracticePaymentBeforeTheTimerExpiresDo') :
      t('waitingForTheBuyerToMarkPaymentEthWill')
    case 'PAYMENT_SENT': return isBuyer(d) ? t('theSellerIsCheckingPaymentOpenADisputeIf') :
      t('theBuyerMarkedPaymentVerifyTheSimulatedPaymentBefore')
    case 'DISPUTE': return t('fundsStayInEscrowUntilARulingShareMore')
    case 'COMPLETED': return t('ethReleasedToTheBuyer')
    case 'CANCELLED': return (d.cancelReason === 'PAYMENT_TIMEOUT' ? t('paymentTimedOut') : '') + t('ethRefundedToTheSeller')
  }
})

let disposed = false
let version = 0
async function refresh(scroll = false) {
  const current = ++version
  try {
    const data = await api<DealRoom>(path)
    if (disposed || version !== current) return
    const box = chat.value
    const stick = scroll || !box || box.scrollTop + box.clientHeight > box.scrollHeight - 80
    if (data.status !== deal.value?.status) emit('changed')
    deal.value = data
    error.value = ''
    await nextTick()
    if (stick && chat.value) chat.value.scrollTop = chat.value.scrollHeight
  } catch (e) { if (version === current && !disposed) error.value = errorText(e) }
}
watch(expired, value => { if (value) void refresh() })
const connection = new HubConnectionBuilder()
  .withUrl('/hubs/p2p', { accessTokenFactory:accessToken })
  .configureLogging(LogLevel.None).withAutomaticReconnect().build()
async function subscribe() {
  try {
    await connection.invoke('Watch', props.id)
    online.value = true
    await refresh()
  } catch { online.value = false }
}
connection.on('changed', (id:string) => { if (id === props.id) void refresh() })
connection.onreconnecting(() => { online.value = false })
connection.onclose(() => { online.value = false })
connection.onreconnected(subscribe)
onMounted(async () => {
  await refresh()
  if (!disposed && deal.value && openDeal(deal.value)) {
    try { await connection.start(); if (!disposed) await subscribe() }
    catch { online.value = false }
  }
})
const fallback = setInterval(() => {
  if (!document.hidden && !online.value && (!deal.value || openDeal(deal.value))) void refresh()
}, 7000)
onBeforeUnmount(() => { disposed = true; clearInterval(fallback); void connection.stop() })

const addMessage = idempotentAction()
function pickFile() {
  const file = picker.value?.files?.[0]
  if (!file || !picker.value) return
  picker.value.value = ''
  // A rejected replacement must not leave the previous file queued for sending.
  attachment.value = undefined
  uploadId = ''
  if (!evidenceFileSchema.safeParse({size:file.size,type:file.type}).success) {
    chatError.value = t('selectAPngJpegOrPdfUpTo5')
    return
  }
  chatError.value = ''
  uploadId = crypto.randomUUID()
  attachment.value = file
}
async function download(id:string, name:string) {
  chatError.value = ''
  try {
    const response = await fetch('/api/v1' + path + '/attachments/' + encodeURIComponent(id), {
      headers: { Authorization:'Bearer ' + await accessToken() }, cache:'no-store', signal:AbortSignal.timeout(30000)
    })
    if (!response.ok) throw new Error()
    const url = URL.createObjectURL(await response.blob())
    const link = document.createElement('a')
    link.href = url
    link.download = name
    link.click()
    window.setTimeout(() => URL.revokeObjectURL(url), 30000)
  } catch { chatError.value = t('couldNotDownloadAttachment') }
}
async function send() {
  const body = draft.value.trim()
  if ((!body && !attachment.value) || sending.value) return
  sending.value = true
  chatError.value = ''
  try {
    if (attachment.value) {
      const data = new FormData()
      data.append('file', attachment.value)
      data.append('requestId', uploadId)
      await api(path + '/attachments', {method:'POST', body:data})
      attachment.value = undefined
    }
    if (body) {
      await addMessage(path + '/messages', {body})
      if (draft.value.trim() === body) draft.value = ''
    }
    await refresh(true)
  } catch (e) { chatError.value = errorText(e) }
  finally { sending.value = false }
}
</script>

<template>
  <div class="p-flow">
    <div class="p-between">
      <RouterLink class="p-row p-link" :to="deal && !isParticipant ? '/p2p/arbitration' : '/p2p/deals'"><ArrowLeft />
        {{ deal && !isParticipant ? t('arbitration') : t('myDeals') }}</RouterLink>
      <button class="p-icon" :aria-label="t('refresh')" @click="refresh()"><RotateCw/></button>
    </div>
    <div v-if="error" class="p-bad" role="alert">{{ error }}</div>
    <div v-else-if="!deal" class="p-loading"></div>
    <div v-if="deal" class="p-layout">
      <section class="p-flow">
        <div class="p-box p-flow">
          <div class="p-between"><h2>P2P-{{ deal.dealNumber }}</h2><span class="p-tag" :data-state="deal.status">{{ states[deal.status] }}</span></div>
          <div class="p-between"><strong class="p-big">{{ eth(deal.amount) }}</strong>
            <b class="p-num">{{ rub(deal.fiatAmount) }}</b></div>
          <div class="p-row p-note"><ShieldCheck/> {{ statusText }}</div>
          <div v-if="deal.status === 'ESCROW_LOCKED'" class="p-between p-alert">
            <Clock3 /> {{ t('paymentWindow2') }} <b class="p-num">{{ timeLeft(deal.paymentDeadlineAt, now) }}</b>
          </div>
          <div class="p-steps">
            <div v-for="(h,i) in deal.history" :key="i">
              <small>{{ clock(h.createdAt) }}</small><span>{{ states[h.toStatus] }}</span>
            </div>
          </div>
          <dl class="p-info">
            <dt>{{ t('buyer') }}</dt><dd><RouterLink class="p-link" :to="'/p2p/trader/'+deal.buyerId">@{{ deal.buyerNickname }}</RouterLink></dd>
            <dt>{{ t('seller') }}</dt><dd><RouterLink class="p-link" :to="'/p2p/trader/'+deal.sellerId">@{{ deal.sellerNickname }}</RouterLink></dd>
            <dt>{{ t('ratePerEth') }}</dt><dd>{{ rub(deal.price) }}</dd>
            <dt>{{ t('paymentMethod') }}</dt><dd>{{ methods[deal.method] }}</dd>
            <dt>{{ t('created') }}</dt><dd>{{ date(deal.createdAt) }}</dd>
          </dl>
          <div v-if="deal.details && openDeal(deal)" class="p-muted-box">
            <span class="p-caption">{{ t('testPaymentDetails') }}</span><p class="p-text">{{ deal.details }}</p>
          </div>
          <details v-if="deal.terms"><summary>{{ t('offerTerms') }}</summary><p class="p-text">{{ deal.terms }}</p></details>
          <div v-if="deal.dispute" class="p-muted-box">
            <span class="p-caption">{{ t('dispute') }} · {{ date(deal.dispute.openedAt) }}</span>
            <p class="p-text">{{ deal.dispute.description }}</p>
            <template v-if="deal.dispute.resolution">
              <b>{{ deal.dispute.resolution === 'RELEASE_TO_BUYER' ? t('awardedToBuyer') : t('awardedToSeller') }}</b>
              <p class="p-text">{{ deal.dispute.resolutionComment }}</p>
            </template>
          </div>
          <DealActions :deal="deal" :expired="expired" @refresh="refresh()"/>
        </div>
        <RouterLink v-if="isParticipant" class="p-between p-link" to="/p2p/transfer">{{ t('accountActivity') }} <ChevronRight/></RouterLink>
      </section>
      <section class="p-box p-flow p-sticky">
        <div class="p-between"><h3 class="p-row"><MessagesSquare/>{{ t('dealChat') }}</h3>
          <small v-if="openDeal(deal)" :class="{'p-green':online}">{{ online ? t('live') : t('refreshingEvery7s') }}</small></div>
        <div ref="chat" class="p-chat" role="log">
          <div v-if="!deal.messages.length" class="p-empty">
            <MessagesSquare/><p>{{ t('messagesFromDealParticipantsWillAppearHere') }}</p>
          </div>
          <div v-for="msg in deal.messages" :key="msg.messageId" class="p-message" :class="{'p-self':msg.senderId === me?.userId}">
            <small>{{ msg.nickname }} · {{ date(msg.createdAt) }}</small>
            <button v-if="msg.attachment" class="p-link" @click="download(msg.messageId, msg.attachment.name)">
              <Download/> {{ msg.attachment.name }} · {{ Math.ceil(msg.attachment.size/1024) }} {{ t('kib') }}
            </button>
            <p v-else class="p-text">{{ msg.body }}</p>
          </div>
        </div>
        <div v-if="chatError" class="p-bad" role="alert">{{ chatError }}</div>
        <div v-if="attachment && openDeal(deal)" class="p-between">
          <small>{{ attachment.name }}</small>
          <button class="p-icon" :aria-label="t('removeAttachment')" :disabled="sending" @click="attachment = undefined"><X/></button>
        </div>
        <form v-if="openDeal(deal)" class="p-message-form" @submit.prevent="send">
          <input ref="picker" hidden type="file" accept="image/png,image/jpeg,application/pdf" @change="pickFile"/>
          <button type="button" class="p-icon" :disabled="sending" :title="t('attachmentUpTo5Mib')" @click="picker?.click()"><Paperclip/></button>
          <textarea v-model="draft" :placeholder="t('message')" maxlength="4000" @keydown.enter.exact.prevent="send"></textarea>
          <button class="p-icon p-primary" :aria-label="t('send')" :disabled="sending || (!draft.trim() && !attachment)"><Send /></button>
        </form>
        <span v-else class="p-note">{{ t('chatClosed') }}</span>
      </section>
    </div>
  </div>
</template>
