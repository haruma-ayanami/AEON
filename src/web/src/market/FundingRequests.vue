<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { ArrowLeft, ArrowUpRight, CircleCheck, CircleX, Plus, RotateCw, ShieldAlert, Trash2 } from 'lucide-vue-next'
import { api, me, notify, post } from '../api'
import { t } from '../i18n'
import { date, errorText, eth, idempotentAction, useList, type Funds } from './trading'
import Modal from './Modal.vue'
import Totp from './Totp.vue'

interface Address { id:string; address:string; label:string; createdAt:string }
interface FundingRequest {
  withdrawalId?:string; depositId?:string; userId:string; nickname:string; address?:string; label?:string
  status:'PENDING'|'APPROVED'|'REJECTED'|'CANCELLED'
  amount:number; createdAt:string; reviewedAt?:string; reason?:string; risk?:string
}
const props = defineProps<{funds?:Funds; admin:boolean; deposit:boolean}>()
const emit = defineEmits<{changed:[]}>()
const endpoint = (props.admin ? '/admin/' : '/funds/') + (props.deposit ? 'deposits' : 'withdrawals')
const {items,error,loading,more,extending,reload,loadMore} = useList<FundingRequest>(() => endpoint)
const awaiting = computed(() => items.value.some(x => x.status === 'PENDING'))
const addresses = ref<Address[]>([])
const selected = ref('')
const target = computed(() => addresses.value.find(a => a.id === selected.value))
const label = ref('')
const rawAddress = ref('')
const amount = ref<number|''>('')
const ceiling = computed(() => me.value?.kycLevel ? 10 : 5)
const max = computed(() => Math.min(props.funds?.available || 0, ceiling.value))
const queueOnly = ref(props.admin)
const filtered = computed(() => items.value.filter(item => !queueOnly.value || item.status === 'PENDING'))
const statuses = computed(() => ({
  PENDING:t('pendingReview'), APPROVED:t('approved'),
  REJECTED:t('rejected'), CANCELLED:t('cancelled')
}))
const code = ref('')
const reason = ref('')
const busy = ref(false)
const warning = ref('')
const addressError = ref('')
const active = ref<FundingRequest>()
const requestFunds = idempotentAction()
const action = ref<''|'add'|'remove'|'withdraw'|'deposit'|'cancel'|'approve'|'reject'>('')
const titles = computed(() => ({
  add:t('allowANewAddress'),
  remove:t('removeAllowedAddress'),
  withdraw:t('confirmSimulatedWithdrawal'),
  deposit:t('requestAPracticeDeposit'),
  cancel:t('cancelRequest'),
  approve:props.deposit ? t('approveSimulatedDeposit') : t('approveSimulatedWithdrawal'),
  reject:t('rejectRequest')
}))
async function loadAddresses() {
  addressError.value = ''
  try {
    addresses.value = await api<Address[]>('/funds/whitelist')
    if (!target.value) selected.value = addresses.value[0]?.id ?? ''
  } catch (e) { addressError.value = errorText(e) }
}
onMounted(() => { if (!props.admin && !props.deposit) void loadAddresses() })
function open(next:typeof action.value, request?:FundingRequest) {
  action.value = next
  active.value = request
  code.value = reason.value = warning.value = label.value = rawAddress.value = ''
}
async function submit() {
  if (!action.value || busy.value) return
  busy.value = true
  warning.value = ''
  const totp = me.value?.twoFactorEnabled ? code.value : undefined
  try {
    if (action.value === 'add') {
      await post('/funds/whitelist', {address:rawAddress.value.trim(),label:label.value.trim(),code:totp})
      await loadAddresses()
      selected.value = addresses.value.find(a => a.address.toLowerCase() === rawAddress.value.trim().toLowerCase())?.id ?? selected.value
    } else if (action.value === 'remove') {
      await api('/funds/whitelist/' + selected.value, {method:'DELETE'})
      await loadAddresses()
    } else if (action.value === 'withdraw' || action.value === 'deposit') {
      await requestFunds(endpoint, props.deposit ? {amount:+amount.value} :
        {whitelistId:selected.value, amount:+amount.value, code:totp})
      amount.value = ''
    } else if (active.value) {
      const path = endpoint + '/' + (active.value.depositId ?? active.value.withdrawalId)
      if (action.value === 'cancel') await post(path + '/cancel', {})
      else await post(path, {approve:action.value === 'approve',reason:reason.value.trim()})
    }
    action.value = ''
    emit('changed')
    await reload(true)
    notify(t('changesSaved'))
  } catch (e) { warning.value = errorText(e) }
  finally { busy.value = false }
}
</script>

<template>
  <div class="p-flow">
    <div class="p-between">
      <RouterLink class="p-row p-link" :to="admin ? '/admin' : '/p2p/transfer'"><ArrowLeft/>{{ admin ? t('administration') : t('p2pAccount') }}</RouterLink>
      <RouterLink v-if="me?.role === 'ADMIN'" class="p-link" :to="deposit ? (admin ? '/p2p/deposit' : '/p2p/deposits-admin') : (admin ? '/p2p/withdraw' : '/p2p/withdrawals-admin')">
        {{ admin ? t('myRequests') : t('reviewRequests') }} ↗
      </RouterLink>
    </div>
    <div class="p-alert p-row"><ShieldAlert/>{{ deposit ? t('practiceDepositsOnlyDoNotSendMoneyOrCryptocurrency') : t('simulatedWithdrawalOfPracticeEthNoBlockchainTransactionWill') }}</div>
    <form v-if="!admin && deposit" class="p-box p-flow" @submit.prevent="open('deposit')">
      <h2>{{ t('practiceDeposit') }}</h2>
      <p v-if="awaiting">{{ t('yourRequestIsPendingYouCanApplyAgainAfter') }}</p>
      <template v-else-if="funds?.canRequestDeposit">
        <p>{{ t('requestUpTo10EthYourP2pBalanceWill') }}</p>
        <label class="p-field">{{ t('amount') }}
          <span class="p-input"><input v-model.number="amount" type="number" step=".00000001" min=".00000001" max="10" placeholder="0.00" required inputmode="decimal"/> ETH</span>
        </label>
        <button class="p-btn p-primary" :disabled="loading || +amount <= 0 || +amount > 10"><Plus/>{{ t('requestDeposit') }}</button>
      </template>
      <p v-else-if="funds" class="p-note">{{ t('practiceDepositsAreDisabled') }}</p>
    </form>
    <div v-if="!admin && !deposit" class="p-layout">
      <form class="p-box p-flow" @submit.prevent="open('withdraw')">
        <h2>{{ t('practiceWithdrawal') }}</h2>
        <div class="p-between"><span class="p-note">{{ t('available') }}</span><strong class="p-num">{{ funds ? eth(funds.available) : '—' }}</strong></div>
        <div v-if="addressError" class="p-bad p-between">{{ addressError }}<button type="button" class="p-btn" @click="loadAddresses">{{ t('retry') }}</button></div>
        <label v-if="addresses.length" class="p-field">{{ t('allowedAddress') }}
          <select v-model="selected" required><option v-for="a in addresses" :key="a.id" :value="a.id">{{ a.label }} · {{ a.address.slice(0,6) }}…{{ a.address.slice(-4) }}</option></select>
        </label>
        <div v-if="target" class="p-between p-note">
          <span class="p-address">{{ target.address }}</span>
          <button type="button" class="p-icon p-red" :aria-label="t('removeAddress')" @click="open('remove')"><Trash2/></button>
        </div>
        <button type="button" class="p-btn" @click="open('add')"><Plus/>{{ t('addEthereumAddress') }}</button>
        <label class="p-field">{{ t('amount') }}
          <span class="p-input"><input v-model.number="amount" type="number" step=".00000001" min=".00000001" :max="max" placeholder="0.00" required inputmode="decimal"/> ETH</span>
        </label>
        <div class="p-note">{{ t('perRequestAndDailyLimit') }} · {{ eth(ceiling) }}</div>
        <button class="p-btn p-primary" :disabled="!target || +amount <= 0 || +amount > max"><ArrowUpRight/>{{ t('requestWithdrawal') }}</button>
      </form>
      <aside class="p-box p-flow">
        <h3>{{ t('howReviewWorks') }}</h3>
        <p>{{ t('1AllowATestEthereumAddressAndEnterThe') }}</p>
        <p>{{ t('2FundsAreReservedDuringReviewYouCanCancel') }}</p>
        <p>{{ t('3ApprovalDebitsOnlyYourAeonBalanceRejectedOr') }}</p>
      </aside>
    </div>
    <section class="p-box p-flow">
      <div class="p-between">
        <h2>{{ admin ? (deposit ? t('depositReview') : t('withdrawalReview')) : t('myRequests') }}</h2>
        <div class="p-switch">
          <button :aria-pressed="queueOnly" @click="queueOnly = true">{{ t('pending') }}</button>
          <button :aria-pressed="!queueOnly" @click="queueOnly = false">{{ t('all') }}</button>
        </div>
        <button class="p-icon" :aria-label="t('refresh')" @click="reload()"><RotateCw/></button>
      </div>
      <div v-if="error" class="p-bad" role="alert">{{ error }}</div>
      <div v-if="loading" class="p-loading"></div>
      <p v-else-if="!filtered.length && !error" class="p-note">{{ t('noMatchingRequests') }}</p>
      <article v-for="item in filtered" :key="item.depositId ?? item.withdrawalId" class="p-flow p-muted-box">
        <div class="p-between">
          <b v-if="admin">@{{ item.nickname }}</b>
          <strong class="p-num">{{ eth(item.amount) }}</strong>
          <span class="p-tag" :data-state="item.status">{{ statuses[item.status] }}</span>
          <small>{{ date(item.createdAt) }}</small>
        </div>
        <div v-if="!deposit"><b>{{ item.label }}</b> · <span class="p-address">{{ item.address }}</span></div>
        <div v-if="item.risk" class="p-bad">{{ t('risk') }} · {{ item.risk }}</div>
        <p v-if="item.reason" class="p-text">{{ item.reason }}</p>
        <small v-if="item.reviewedAt">{{ t('reviewed') }} · {{ date(item.reviewedAt) }}</small>
        <div v-if="item.status === 'PENDING'" class="p-row">
          <button v-if="!admin" class="p-btn p-danger" @click="open('cancel',item)">{{ t('cancel2') }}</button>
          <template v-else-if="item.userId !== me?.userId">
            <button class="p-btn p-primary" :disabled="!!item.risk || (deposit && !funds?.canRequestDeposit)" @click="open('approve',item)"><CircleCheck/>{{ t('approve2') }}</button>
            <button class="p-btn p-danger" @click="open('reject',item)"><CircleX/>{{ t('reject') }}</button>
          </template>
          <span v-else class="p-note">{{ t('anotherAdministratorMustReviewYourRequest') }}</span>
        </div>
      </article>
      <button v-if="more" class="p-btn" :disabled="extending" @click="loadMore">{{ t('loadMore2') }}</button>
    </section>
    <Modal v-if="action" :title="titles[action]" :busy="busy" @close="action = ''">
      <form class="p-flow" @submit.prevent="submit">
        <template v-if="action === 'add'">
          <label class="p-field">{{ t('label') }}<input v-model.trim="label" required maxlength="64" :placeholder="t('practiceAddress')"/></label>
          <label class="p-field">{{ t('ethereumAddress') }}<input v-model.trim="rawAddress" required pattern="0x[0-9a-fA-F]{40}" maxlength="42" placeholder="0x…"/></label>
        </template>
        <template v-else>
          <strong v-if="action !== 'remove'" class="p-big">{{ eth(active?.amount ?? +amount) }}</strong>
          <b v-if="active">@{{ active.nickname }}</b>
          <span v-if="!deposit" class="p-address">{{ active?.address || target?.address }}</span>
          <p class="p-note">{{ t('simulationOnlyNothingWillBeBroadcast') }}</p>
        </template>
        <Totp v-if="['add','withdraw'].includes(action)" v-model="code"/>
        <label v-if="['approve','reject'].includes(action)" class="p-field">{{ action === 'reject' ? t('rejectionReason') : t('commentOptional') }}
          <textarea v-model.trim="reason" :required="action==='reject'" maxlength="500"></textarea>
        </label>
        <div v-if="warning" class="p-bad" role="alert">{{ warning }}</div>
        <button class="p-btn" :class="['reject','remove','cancel'].includes(action) ? 'p-danger' : 'p-primary'" :disabled="busy || (action==='reject' && !reason)">{{ t('confirm') }}</button>
      </form>
    </Modal>
  </div>
</template>
