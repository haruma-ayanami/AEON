<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowDownLeft, ArrowUpRight, LockKeyhole, Plus, Send, Wallet, ShieldCheck } from 'lucide-vue-next'
import { me, notify, post, t } from '../api'
import { date, errorText, eth, idempotentAction, useList, type Funds, type Entry } from './trading'
import Modal from './Modal.vue'
import Totp from './Totp.vue'

const props = defineProps<{ funds?:Funds }>()
const emit = defineEmits<{changed:[]}>()
const nickname = ref('')
const code = ref('')
const amount = ref<number|''>('')
const pending = ref(false)
const confirm = ref(false)
const warning = ref('')
const send = idempotentAction()
const {items,error,loading,reload,more,extending,loadMore} = useList<Entry>(() => '/funds/history')
const operations = computed<Record<string,string>>(() => ({
  DEPOSIT:t('Пополнение','Deposit'), TRANSFER:t('Перевод','Transfer'),
  ESCROW_LOCK:t('Резерв эскроу','Escrow hold'), ESCROW_RELEASE:t('Выпуск эскроу','Escrow release'),
  ESCROW_REFUND:t('Возврат эскроу','Escrow refund'), WITHDRAWAL_HOLD:t('Резерв для вывода','Withdrawal hold'),
  WITHDRAWAL_REVERT:t('Возврат резерва','Withdrawal refund')
}))
const valid = computed(() => nickname.value !== me.value?.nickname && +amount.value > 0 && +amount.value <= (props.funds?.available || 0))
async function submit(claim:boolean) {
  if (pending.value || (!claim && !valid.value)) return
  pending.value = true
  warning.value = ''
  try {
    if (claim) await post('/funds/claim',{})
    else await send('/funds/transfer', {nickname:nickname.value, amount:+amount.value, code:me.value?.twoFactorEnabled ? code.value : undefined})
    notify(claim ? t('Счёт пополнен','Account credited') : t('Перевод выполнен','Transfer complete'))
    confirm.value = false
    nickname.value = ''
    amount.value = ''
    emit('changed')
    await reload(true)
  } catch (e) { warning.value = errorText(e) }
  finally { pending.value = false }
}
</script>

<template>
  <div class="p-flow">
    <div class="p-layout">
      <section class="p-box p-flow">
        <h2 class="p-row"><Wallet />{{ t('Учебный счёт P2P','Practice P2P account') }}</h2>
        <div class="p-caption">{{ t('Доступно','Available') }}</div>
        <strong class="p-big">{{ funds ? eth(funds.available) : '—' }}</strong>
        <div class="p-row"><LockKeyhole />{{ t('В резерве','Reserved') }} <b>{{ funds ? eth(funds.locked) : '—' }}</b></div>
        <p class="p-note">{{ t('Это внутренние тестовые ETH. Они не связаны с балансом Sepolia, их можно переводить другим пользователям AEON и использовать в учебных сделках.', 'These practice ETH are separate from Sepolia. Send them to AEON users or use them in practice deals.') }}</p>
        <button v-if="funds?.canClaim" class="p-btn p-primary" :disabled="pending" @click="submit(true)"><Plus/>{{ t('Получить 10 ETH однократно','Claim 10 ETH once') }}</button>
        <RouterLink class="p-btn" to="/p2p/deposit"><ArrowDownLeft/>{{ t('Учебные пополнения','Practice deposits') }}</RouterLink>
        <RouterLink v-if="me?.role === 'ADMIN'" class="p-btn" to="/p2p/deposits-admin"><ShieldCheck/>{{ t('Проверить пополнения','Review deposits') }}</RouterLink>
        <RouterLink class="p-btn" to="/p2p/withdraw"><ArrowUpRight/>{{ t('Учебный вывод и адреса','Practice withdrawals & addresses') }}</RouterLink>
        <RouterLink v-if="me?.role === 'ADMIN'" class="p-btn" to="/p2p/withdrawals-admin"><ShieldCheck/>{{ t('Проверить заявки на вывод','Review withdrawal requests') }}</RouterLink>
        <RouterLink v-if="me" class="p-link" :to="'/p2p/trader/'+me.userId">{{ t('Моя статистика и отзывы','My statistics and reviews') }} ↗</RouterLink>
      </section>
      <form class="p-box p-flow" @submit.prevent="warning = ''; code = ''; confirm = true">
        <h2>{{ t('Внутренний перевод','Internal transfer') }}</h2>
        <label class="p-field">{{ t('Никнейм получателя','Recipient nickname') }}
          <span class="p-input">@<input v-model.trim="nickname" autocomplete="off" placeholder="nickname" maxlength="32" pattern="[a-zA-Z0-9_]{3,32}" required /></span>
        </label>
        <label class="p-field">{{ t('Сумма','Amount') }}
          <span class="p-input"><input v-model.number="amount" type="number" step=".00000001" min=".00000001" :max="funds?.available" placeholder="0.00" required inputmode="decimal"/>
            <button type="button" class="p-link" @click="amount = funds?.available || 0">{{ t('Всё','All') }}</button> ETH</span>
        </label>
        <p v-if="nickname === me?.nickname" class="p-red">{{ t('Выберите другого получателя','Choose another recipient') }}</p>
        <p v-if="funds && +amount > funds.available" class="p-red">{{ t('Недостаточно средств','Insufficient balance') }}</p>
        <button class="p-btn p-primary" :disabled="!valid || pending || !nickname"><Send/>{{ t('Перевести','Transfer') }}</button>
      </form>
    </div>
    <div v-if="warning && !confirm" class="p-bad" role="alert">{{ warning }}</div>
    <section class="p-box p-flow">
      <h2>{{ t('Операции по счёту','Account activity') }}</h2>
      <div v-if="error" class="p-bad p-between">{{ error }} <button class="p-btn" @click="reload()">{{ t('Обновить','Refresh') }}</button></div>
      <div v-if="loading" class="p-loading"></div>
      <p v-else-if="!items.length && !error" class="p-note">{{ t('Здесь появятся пополнения, переводы и операции эскроу.', 'Deposits, transfers and escrow activity will appear here.') }}</p>
      <div v-else>
        <div v-for="entry in items" :key="entry.journalId" class="p-entry">
          <span class="p-avatar"><ArrowDownLeft v-if="entry.amount >= 0" /><ArrowUpRight v-else /></span>
          <div><b>{{ operations[entry.operation] || entry.operation }}</b><small>{{ date(entry.createdAt) }} · {{ entry.description }}</small></div>
          <RouterLink v-if="entry.dealId" :to="'/p2p/deals/'+entry.dealId" class="p-link">{{ t('Сделка','Deal') }} ↗</RouterLink>
          <div class="p-end"><b class="p-num" :class="{'p-green':entry.amount>0}">{{ entry.amount>0 ? '+' : '' }}{{ eth(entry.amount) }}</b>
            <small>{{ t('Остаток','Balance') }} {{ eth(entry.balanceAfter) }}</small></div>
        </div>
      </div>
      <button v-if="more" class="p-btn" :disabled="extending" @click="loadMore">{{ t('Показать ещё','Load more') }}</button>
    </section>
    <Modal v-if="confirm" :title="t('Подтвердите перевод','Confirm transfer')" :busy="pending" @close="confirm = false; warning = ''">
      <strong class="p-big">{{ eth(+amount) }}</strong>
      <p>{{ t('Получатель','Recipient') }} <b>@{{ nickname }}</b></p>
      <p class="p-note">{{ t('После подтверждения отменить перевод нельзя.','This transfer cannot be undone.') }}</p>
      <form class="p-flow" @submit.prevent="submit(false)">
        <Totp v-model="code"/>
        <div v-if="warning" class="p-bad" role="alert">{{ warning }}</div>
        <button class="p-btn p-primary" :disabled="pending || !valid">{{ t('Подтвердить','Confirm') }}</button>
      </form>
    </Modal>
  </div>
</template>
