<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import PaymentDetails from './PaymentDetails.vue'
import { Clock3, ShieldCheck } from 'lucide-vue-next'
import { api, me, notify, t } from '../api'
import { errorText, eth, idempotentAction, methods, quote, rub, type Funds, type Method, type Side } from './trading'

const props = defineProps<{ funds?:Funds; offerId?:string }>()
const form = reactive({
  side:'SELL' as Side, price:'' as number|'', totalAmount:'' as number|'',
  minOrderFiat:'' as number|'', maxOrderFiat:'' as number|'',
  method:'SBP' as Method, paymentWindowMin:15, terms:'', details:''
})
const total = computed(() => quote(+form.totalAmount, +form.price))
const insufficient = computed(() => form.side === 'SELL' && +form.totalAmount > (props.funds?.available ?? 0))
const invalid = computed(() => +form.maxOrderFiat < +form.minOrderFiat || +form.maxOrderFiat > total.value)
const router = useRouter()
const error = ref('')
const busy = ref(false)
const create = idempotentAction()
onMounted(async()=>{
  if(!props.offerId)return
  busy.value=true
  try{
    const saved=await api<typeof form & {status:string}>('/p2p/offers/'+props.offerId)
    if(!['ACTIVE','PAUSED'].includes(saved.status))throw new Error(t('Объявление нельзя изменить','This offer cannot be edited'))
    Object.assign(form,saved)
  }catch(e){error.value=errorText(e)}
  finally{busy.value=false}
})
async function publish() {
  if (busy.value || insufficient.value || invalid.value) return
  busy.value = true
  error.value = ''
  try {
    await create(props.offerId?'/p2p/offers/'+props.offerId+'/replace':'/p2p/offers',
      {side:form.side,price:form.price,totalAmount:form.totalAmount,minOrderFiat:form.minOrderFiat,
        maxOrderFiat:form.maxOrderFiat,method:form.method,paymentWindowMin:form.paymentWindowMin,
        terms:form.terms,details:form.side === 'SELL' ? form.details.trim() : null})
    notify(t('Объявление опубликовано','Offer published'))
    await router.push('/p2p/offers')
  } catch (e) { error.value = errorText(e) }
  finally { busy.value = false }
}
</script>

<template>
  <form class="p-layout" @submit.prevent="publish">
    <section class="p-box p-flow">
      <h2>{{ offerId?t('Изменить объявление','Edit offer'):t('Новое объявление','New offer') }}</h2>
      <p v-if="offerId" class="muted">{{t('Будет опубликована новая версия. Текущие сделки сохранят прежние условия.','A new version will be published. Existing deals keep their original terms.')}}</p>
      <div class="p-caption">{{ t('1 · Направление','1 · Direction') }}</div>
      <div class="p-row">
        <div class="p-switch">
          <button type="button" :aria-pressed="form.side === 'BUY'" @click="form.side = 'BUY'">{{ t('Покупаю','Buying') }}</button>
          <button type="button" :aria-pressed="form.side === 'SELL'" @click="form.side = 'SELL'">{{ t('Продаю','Selling') }}</button>
        </div>
        <b>ETH {{ t('за','for') }} ₽ RUB</b>
      </div>
      <div class="p-caption">{{ t('2 · Фиксированный курс и объём','2 · Fixed rate and volume') }}</div>
      <div class="p-pair">
        <label class="p-field">{{ t('Курс за 1 ETH','Rate per ETH') }}
          <span class="p-input"><input v-model.number="form.price" type="number" step=".01" min=".01" max="1000000000" placeholder="0.00" required inputmode="decimal"/> ₽</span>
        </label>
        <label class="p-field">{{ t('Всего','Total') }}
          <span class="p-input"><input v-model.number="form.totalAmount" type="number" min=".00000001" max="1000000" step=".00000001" placeholder="0.00" required inputmode="decimal"/> ETH</span>
        </label>
      </div>
      <div v-if="insufficient" class="p-bad">{{ t('Недостаточно средств. Доступно','Insufficient balance. Available') }} {{ eth(funds?.available || 0) }}
        <RouterLink class="p-link" to="/p2p/transfer">{{ t('К счёту','My account') }}</RouterLink></div>
      <div class="p-between"><span class="p-caption">{{ t('3 · Лимиты на сделку','3 · Per order limits') }}</span><b>{{ rub(total) }}</b></div>
      <div class="p-pair">
        <label class="p-field">{{ t('Минимум','Minimum') }}
          <span class="p-input"><input v-model.number="form.minOrderFiat" type="number" min=".01" step=".01" :max="total" placeholder="0" required inputmode="decimal"/> ₽</span>
        </label>
        <label class="p-field">{{ t('Максимум','Maximum') }}
          <span class="p-input"><input v-model.number="form.maxOrderFiat" type="number" :min="form.minOrderFiat || .01" :max="total" step=".01" placeholder="0" required inputmode="decimal"/>
            <button type="button" class="p-link" @click="form.maxOrderFiat = total">{{ t('Всё','All') }}</button> ₽</span>
        </label>
      </div>
      <div v-if="invalid && form.maxOrderFiat" class="p-bad">{{ t('Максимум должен быть между минимумом и полной суммой объявления.', 'Maximum must be between minimum and total value.') }}</div>
      <div class="p-caption">{{ t('4 · Оплата и условия','4 · Payment and terms') }}</div>
      <div class="p-pair">
        <label class="p-field">{{ t('Способ оплаты','Payment method') }}
          <select v-model="form.method" @change="form.details = ''"><option v-for="(label,key) in methods" :key="key" :value="key">{{ label }}</option></select>
        </label>
        <label class="p-field">{{ t('Время на оплату','Payment window') }}
          <select v-model.number="form.paymentWindowMin"><option v-for="n in [15,20,30,45,60]" :key="n" :value="n">{{ n }} {{ t('мин','min') }}</option></select>
        </label>
      </div>
      <PaymentDetails v-if="form.side === 'SELL'" v-model="form.details" :method="form.method"/>
      <label class="p-field">{{ t('Публичные условия','Public terms') }}
        <textarea v-model="form.terms" maxlength="2000" :placeholder="t('Условия для второй стороны сделки','Terms for your trading partner')"></textarea>
      </label>
    </section>
    <aside class="p-box p-flow p-sticky">
      <span class="p-caption">{{ t('Предпросмотр','Preview') }}</span>
      <div class="p-person"><span class="p-avatar">{{ me?.nickname.slice(0,2).toUpperCase() }}</span><b>{{ me?.nickname }}</b></div>
      <div class="p-between"><strong class="p-big">{{ rub(+form.price) }}</strong>
        <span>{{ form.side === 'SELL' ? t('Продаю','Selling') : t('Покупаю','Buying') }}</span></div>
      <div>{{ eth(+form.totalAmount) }} · {{ rub(+form.minOrderFiat) }} – {{ rub(+form.maxOrderFiat) }}</div>
      <div class="p-between"><span class="p-method">{{ methods[form.method] }}</span><span class="p-time"><Clock3/> {{ form.paymentWindowMin }} {{ t('мин','min') }}</span></div>
      <p v-if="form.terms" class="p-text">{{ form.terms }}</p>
      <p class="p-note p-row"><ShieldCheck/> {{ t('Средства продавца резервируются при открытии сделки.', 'Seller funds will be reserved when a deal opens.') }}</p>
      <div v-if="error" role="alert" class="p-bad">{{ error }}</div>
      <button class="p-btn p-primary" :disabled="busy || insufficient || (invalid && !!form.maxOrderFiat) || (form.side === 'SELL' && !form.details)">{{ t('Опубликовать','Publish') }}</button>
      <RouterLink class="p-btn" to="/p2p/offers">{{ t('Отменить','Cancel') }}</RouterLink>
    </aside>
  </form>
</template>
