<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { CreditCard, Plus, Trash2 } from 'lucide-vue-next'
import { api, notify, post } from '../api'
import { t } from '../i18n'
import { errorText, methods, type Method } from './trading'
import Modal from './Modal.vue'

type Payment = { id:string; method:Method; label:string; details:string }
const props = defineProps<{ method?:Method }>()
const details = defineModel<string>({default:''})
const records = ref<Payment[]>([])
const available = computed(() => records.value.filter(d => d.method === props.method))
const selected = computed(() => available.value.find(x => x.details === details.value)?.id ?? '')
const busy = ref(false)
const warning = ref('')
const error = ref('')
const adding = ref(false)
const remove = ref<Payment>()
const method = ref<Method>('SBP')
const label = ref('')
const example = ref('')
async function refresh() {
  error.value = ''
  try { records.value = await api<Payment[]>('/payment-details') }
  catch (e) { error.value = errorText(e) }
}
onMounted(refresh)
function select(e:Event) {
  const id = (e.target as HTMLSelectElement).value
  details.value = available.value.find(d => d.id === id)?.details ?? ''
}
function open() {
  warning.value = ''
  adding.value = true
  method.value = props.method ?? 'SBP'
  label.value = ''
  example.value = details.value
}
async function submit() {
  if (busy.value) return
  warning.value = ''
  busy.value = true
  try {
    if (remove.value) {
      await api('/payment-details/' + remove.value.id, {method:'DELETE'})
      remove.value = undefined
      notify(t('paymentDetailsDeleted'))
    } else {
      await post('/payment-details', {method:method.value, label:label.value.trim(), details:example.value.trim()})
      if (props.method) details.value = example.value.trim()
      adding.value = false
      notify(t('paymentDetailsSaved'))
    }
    await refresh()
  } catch (e) { warning.value = errorText(e) }
  finally { busy.value = false }
}
</script>
<template>
  <div v-if="props.method" class="p-flow">
    <div class="p-between">
      <b>{{ t('fictionalDetailsForBuyer') }}</b>
      <button type="button" class="p-link p-row" @click="open"><Plus/>{{ t('saveTemplate') }}</button>
    </div>
    <label v-if="available.length" class="p-field">{{ t('savedDetails') }} · {{ methods[props.method] }}
      <select :value="selected" @change="select"><option value="">{{ t('enterManually') }}</option>
        <option v-for="item in available" :key="item.id" :value="item.id">{{ item.label }}</option>
      </select>
    </label>
    <textarea v-model.trim="details" :aria-label="t('fictionalDetails')" required maxlength="500" :placeholder="t('forExamplePracticeAccount123')"></textarea>
  </div>
  <section v-else class="p-box p-flow">
    <div class="p-between">
      <h2>{{ t('paymentDetails2') }}</h2>
      <button class="p-btn p-primary" @click="open"><Plus/>{{ t('addTemplate') }}</button>
    </div>
    <p class="p-note">{{ t('createTemplatesForPracticeDealsUseFictionalPaymentDetails') }}</p>
    <div v-if="!records.length && !error" class="p-empty">
      <CreditCard/><p>{{ t('noSavedPaymentDetailsYet') }}</p>
    </div>
    <div v-for="item in records" :key="item.id" class="p-muted-box">
      <div class="p-between">
        <b>{{ item.label }}</b>
        <span class="p-method">{{ methods[item.method] }}</span>
        <button class="p-icon p-red" :aria-label="t('delete')" @click="remove = item; warning = ''"><Trash2/></button>
      </div>
      <details><summary>{{ t('showDetails') }}</summary><p class="p-text">{{ item.details }}</p></details>
    </div>
  </section>
  <div v-if="error" class="p-bad p-between" role="alert">{{ error }}<button type="button" class="p-btn" @click="refresh">{{ t('retry') }}</button></div>
  <Modal v-if="adding || remove" :title="remove ? t('deleteTemplate') : t('newTemplate')" :busy="busy" @close="adding = false; remove = undefined">
    <form class="p-flow" @submit.stop.prevent="submit">
      <p v-if="remove">{{ remove.label }} · {{ methods[remove.method] }}</p>
      <template v-else>
        <label class="p-field">{{ t('paymentMethod') }}
          <select v-model="method" :disabled="!!props.method"><option v-for="(value,key) in methods" :key="key" :value="key">{{ value }}</option></select>
        </label>
        <label class="p-field">{{ t('label') }}<input v-model.trim="label" required maxlength="64" :placeholder="t('demoBank')" /></label>
        <label class="p-field">{{ t('fictionalPaymentDetailsOnly') }}
          <textarea v-model.trim="example" maxlength="500" required></textarea>
        </label>
      </template>
      <div v-if="warning" class="p-bad" role="alert">{{ warning }}</div>
      <button class="p-btn" :class="remove ? 'p-danger' : 'p-primary'" :disabled="busy || (adding && (!example.trim() || !label.trim()))">{{ remove ? t('delete') : t('save') }}</button>
    </form>
  </Modal>
</template>
