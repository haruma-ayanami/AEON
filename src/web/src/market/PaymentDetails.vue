<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { CreditCard, Plus, Trash2 } from 'lucide-vue-next'
import { api, notify, post, t } from '../api'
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
      notify(t('Реквизиты удалены','Payment details deleted'))
    } else {
      await post('/payment-details', {method:method.value, label:label.value.trim(), details:example.value.trim()})
      if (props.method) details.value = example.value.trim()
      adding.value = false
      notify(t('Реквизиты сохранены','Payment details saved'))
    }
    await refresh()
  } catch (e) { warning.value = errorText(e) }
  finally { busy.value = false }
}
</script>
<template>
  <div v-if="props.method" class="p-flow">
    <div class="p-between">
      <b>{{ t('Вымышленные реквизиты для покупателя','Fictional details for buyer') }}</b>
      <button type="button" class="p-link p-row" @click="open"><Plus/>{{ t('Добавить шаблон','Save template') }}</button>
    </div>
    <label v-if="available.length" class="p-field">{{ t('Сохранённые реквизиты','Saved details') }} · {{ methods[props.method] }}
      <select :value="selected" @change="select"><option value="">{{ t('Ввести вручную','Enter manually') }}</option>
        <option v-for="item in available" :key="item.id" :value="item.id">{{ item.label }}</option>
      </select>
    </label>
    <textarea v-model.trim="details" :aria-label="t('Вымышленные реквизиты','Fictional details')" required maxlength="500" :placeholder="t('Например, учебный счёт 123','For example, practice account 123')"></textarea>
  </div>
  <section v-else class="p-box p-flow">
    <div class="p-between">
      <h2>{{ t('Реквизиты','Payment details') }}</h2>
      <button class="p-btn p-primary" @click="open"><Plus/>{{ t('Добавить шаблон','Add template') }}</button>
    </div>
    <p class="p-note">{{ t('Создайте шаблоны для учебных сделок. Используйте только вымышленные реквизиты.', 'Create templates for practice deals. Use fictional payment details only.') }}</p>
    <div v-if="!records.length && !error" class="p-empty">
      <CreditCard/><p>{{ t('Сохранённых реквизитов пока нет.', 'No saved payment details yet.') }}</p>
    </div>
    <div v-for="item in records" :key="item.id" class="p-muted-box">
      <div class="p-between">
        <b>{{ item.label }}</b>
        <span class="p-method">{{ methods[item.method] }}</span>
        <button class="p-icon p-red" :aria-label="t('Удалить','Delete')" @click="remove = item; warning = ''"><Trash2/></button>
      </div>
      <details><summary>{{ t('Показать реквизиты','Show details') }}</summary><p class="p-text">{{ item.details }}</p></details>
    </div>
  </section>
  <div v-if="error" class="p-bad p-between" role="alert">{{ error }}<button type="button" class="p-btn" @click="refresh">{{ t('Повторить','Retry') }}</button></div>
  <Modal v-if="adding || remove" :title="remove ? t('Удалить шаблон?','Delete template?') : t('Новый шаблон','New template')" :busy="busy" @close="adding = false; remove = undefined">
    <form class="p-flow" @submit.stop.prevent="submit">
      <p v-if="remove">{{ remove.label }} · {{ methods[remove.method] }}</p>
      <template v-else>
        <label class="p-field">{{ t('Способ оплаты','Payment method') }}
          <select v-model="method" :disabled="!!props.method"><option v-for="(value,key) in methods" :key="key" :value="key">{{ value }}</option></select>
        </label>
        <label class="p-field">{{ t('Название','Label') }}<input v-model.trim="label" required maxlength="64" :placeholder="t('Демо-банк','Demo bank')" /></label>
        <label class="p-field">{{ t('Только вымышленные реквизиты','Fictional payment details only') }}
          <textarea v-model.trim="example" maxlength="500" required></textarea>
        </label>
      </template>
      <div v-if="warning" class="p-bad" role="alert">{{ warning }}</div>
      <button class="p-btn" :class="remove ? 'p-danger' : 'p-primary'" :disabled="busy || (adding && (!example.trim() || !label.trim()))">{{ remove ? t('Удалить','Delete') : t('Сохранить','Save') }}</button>
    </form>
  </Modal>
</template>
