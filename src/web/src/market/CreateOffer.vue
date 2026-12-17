<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { useForm } from 'vee-validate'
import { z } from 'zod'
import PaymentDetails from './PaymentDetails.vue'
import { Clock3, ShieldCheck } from 'lucide-vue-next'
import { api, me, notify } from '../api'
import { t } from '../i18n'
import { errorText, eth, idempotentAction, methods, quote, rub, type Funds, type Method, type Side } from './trading'

const props = defineProps<{ funds?:Funds; offerId?:string }>()
const initialValues = {
  side:'SELL' as Side, price:'' as number|'', totalAmount:'' as number|'',
  minOrderFiat:'' as number|'', maxOrderFiat:'' as number|'',
  method:'SBP' as Method, paymentWindowMin:15, terms:'', details:''
}
type OfferForm = typeof initialValues
const { defineField, setValues, handleSubmit, errors, isSubmitting } = useForm<OfferForm>({
  initialValues,
  validationSchema: computed(() => ({
    price: (value: unknown) => z.number().positive().max(1e9).safeParse(value).success || t('checkTheAssetAmount'),
    totalAmount: (value: unknown) => z.number().positive().max(1e6).safeParse(value).success || t('checkTheAssetAmount'),
    minOrderFiat: (value: unknown) => z.number().positive().safeParse(value).success || t('checkTheAssetAmount'),
    maxOrderFiat: (value: unknown) => z.number().positive().safeParse(value).success || t('checkTheAssetAmount'),
  })),
})
const form = reactive({
  side: defineField('side')[0], price: defineField('price')[0], totalAmount: defineField('totalAmount')[0],
  minOrderFiat: defineField('minOrderFiat')[0], maxOrderFiat: defineField('maxOrderFiat')[0],
  method: defineField('method')[0], paymentWindowMin: defineField('paymentWindowMin')[0],
  terms: defineField('terms')[0], details: defineField('details')[0],
})
const total = computed(() => quote(+form.totalAmount, +form.price))
const insufficient = computed(() => form.side === 'SELL' && +form.totalAmount > (props.funds?.available ?? 0))
const invalid = computed(() => +form.maxOrderFiat < +form.minOrderFiat || +form.maxOrderFiat > total.value)
const router = useRouter()
const error = ref('')
const loading = ref(false)
const busy = computed(() => loading.value || isSubmitting.value)
const create = idempotentAction()
onMounted(async()=>{
  if(!props.offerId)return
  loading.value=true
  try{
    const saved=await api<typeof form & {status:string}>('/p2p/offers/'+props.offerId)
    if(!['ACTIVE','PAUSED'].includes(saved.status))throw new Error(t('thisOfferCannotBeEdited'))
    setValues(saved)
  }catch(e){error.value=errorText(e)}
  finally{loading.value=false}
})
const publish = handleSubmit(async () => {
  if (loading.value || insufficient.value || invalid.value) return

  error.value = ''
  try {
    await create(props.offerId?'/p2p/offers/'+props.offerId+'/replace':'/p2p/offers',
      {side:form.side,price:form.price,totalAmount:form.totalAmount,minOrderFiat:form.minOrderFiat,
        maxOrderFiat:form.maxOrderFiat,method:form.method,paymentWindowMin:form.paymentWindowMin,
        terms:form.terms,details:form.side === 'SELL' ? form.details.trim() : null})
    notify(t('offerPublished'))
    await router.push('/p2p/offers')
  } catch (e) { error.value = errorText(e) }

})
</script>

<template>
  <form class="p-layout" @submit.prevent="publish">
    <section class="p-box p-flow">
      <h2>{{ offerId?t('editOffer'):t('newOffer') }}</h2>
      <p v-if="offerId" class="muted">{{t('aNewVersionWillBePublishedExistingDealsKeep')}}</p>
      <div class="p-caption">{{ t('1Direction') }}</div>
      <div class="p-row">
        <div class="p-switch">
          <button type="button" :aria-pressed="form.side === 'BUY'" @click="form.side = 'BUY'">{{ t('buying') }}</button>
          <button type="button" :aria-pressed="form.side === 'SELL'" @click="form.side = 'SELL'">{{ t('selling') }}</button>
        </div>
        <b>ETH {{ t('for') }} ₽ RUB</b>
      </div>
      <div class="p-caption">{{ t('2FixedRateAndVolume') }}</div>
      <div class="p-pair">
        <label class="p-field">{{ t('ratePerEth') }}
          <span class="p-input"><input v-model.number="form.price" type="number" step=".01" min=".01" max="1000000000" placeholder="0.00" required inputmode="decimal"/> ₽</span>
        </label>
        <label class="p-field">{{ t('total') }}
          <span class="p-input"><input v-model.number="form.totalAmount" type="number" min=".00000001" max="1000000" step=".00000001" placeholder="0.00" required inputmode="decimal"/> ETH</span>
        </label>
      </div>
      <div v-if="insufficient" class="p-bad">{{ t('insufficientBalanceAvailable') }} {{ eth(funds?.available || 0) }}
        <RouterLink class="p-link" to="/p2p/transfer">{{ t('myAccount') }}</RouterLink></div>
      <div class="p-between"><span class="p-caption">{{ t('3PerOrderLimits') }}</span><b>{{ rub(total) }}</b></div>
      <div class="p-pair">
        <label class="p-field">{{ t('minimum') }}
          <span class="p-input"><input v-model.number="form.minOrderFiat" type="number" min=".01" step=".01" :max="total" placeholder="0" required inputmode="decimal"/> ₽</span>
        </label>
        <label class="p-field">{{ t('maximum') }}
          <span class="p-input"><input v-model.number="form.maxOrderFiat" type="number" :min="form.minOrderFiat || .01" :max="total" step=".01" placeholder="0" required inputmode="decimal"/>
            <button type="button" class="p-link" @click="form.maxOrderFiat = total">{{ t('all2') }}</button> ₽</span>
        </label>
      </div>
      <div v-if="invalid && form.maxOrderFiat" class="p-bad">{{ t('maximumMustBeBetweenMinimumAndTotalValue') }}</div>
      <div class="p-caption">{{ t('4PaymentAndTerms') }}</div>
      <div class="p-pair">
        <label class="p-field">{{ t('paymentMethod') }}
          <select v-model="form.method" @change="form.details = ''"><option v-for="(label,key) in methods" :key="key" :value="key">{{ label }}</option></select>
        </label>
        <label class="p-field">{{ t('paymentWindow') }}
          <select v-model.number="form.paymentWindowMin"><option v-for="n in [15,20,30,45,60]" :key="n" :value="n">{{ n }} {{ t('min') }}</option></select>
        </label>
      </div>
      <PaymentDetails v-if="form.side === 'SELL'" v-model="form.details" :method="form.method"/>
      <label class="p-field">{{ t('publicTerms') }}
        <textarea v-model="form.terms" maxlength="2000" :placeholder="t('termsForYourTradingPartner')"></textarea>
      </label>
    </section>
    <aside class="p-box p-flow p-sticky">
      <span class="p-caption">{{ t('preview') }}</span>
      <div class="p-person"><span class="p-avatar">{{ me?.nickname.slice(0,2).toUpperCase() }}</span><b>{{ me?.nickname }}</b></div>
      <div class="p-between"><strong class="p-big">{{ rub(+form.price) }}</strong>
        <span>{{ form.side === 'SELL' ? t('selling') : t('buying') }}</span></div>
      <div>{{ eth(+form.totalAmount) }} · {{ rub(+form.minOrderFiat) }} – {{ rub(+form.maxOrderFiat) }}</div>
      <div class="p-between"><span class="p-method">{{ methods[form.method] }}</span><span class="p-time"><Clock3/> {{ form.paymentWindowMin }} {{ t('min') }}</span></div>
      <p v-if="form.terms" class="p-text">{{ form.terms }}</p>
      <p class="p-note p-row"><ShieldCheck/> {{ t('sellerFundsWillBeReservedWhenADealOpens') }}</p>
      <p v-for="(message,field) in errors" :key="field" role="alert" class="p-bad">{{ message }}</p><div v-if="error" role="alert" class="p-bad">{{ error }}</div>
      <button class="p-btn p-primary" :disabled="busy || insufficient || (invalid && !!form.maxOrderFiat) || (form.side === 'SELL' && !form.details)">{{ t('publish') }}</button>
      <RouterLink class="p-btn" to="/p2p/offers">{{ t('cancel2') }}</RouterLink>
    </aside>
  </form>
</template>
