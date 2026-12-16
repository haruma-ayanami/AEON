<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ArrowLeft, ThumbsDown, ThumbsUp } from 'lucide-vue-next'
import { api, t } from '../api'
import { date, errorText, locale, type Rating } from './trading'

interface Trader {
  userId:string; nickname:string; kycLevel:number; createdAt:string; completed:number; cancelled:number
  positive:number; negative:number
  feedback:{nickname:string;rating:Rating;comment:string;createdAt:string}[]
}
const props = defineProps<{id:string}>()
const trader = ref<Trader>()
const busy = ref(false)
const warning = ref('')
const more = ref(false)
async function load() {
  if (busy.value) return
  warning.value = ''
  busy.value = true
  const previous = trader.value?.feedback || []
  try {
    const data = await api<Trader>('/p2p/traders/' + encodeURIComponent(props.id) + '?offset=' + previous.length + '&limit=21')
    more.value = data.feedback.length > 20
    trader.value = { ...data, feedback:[...previous, ...data.feedback.slice(0,20)] }
  } catch (e) { warning.value = errorText(e) }
  finally { busy.value = false }
}
onMounted(load)
</script>
<template>
  <div class="p-flow">
    <RouterLink class="p-row p-link" to="/p2p"><ArrowLeft/>{{ t('К объявлениям','Browse offers') }}</RouterLink>
    <div v-if="warning" class="p-bad p-between" role="alert">{{ warning }}<button class="p-btn" @click="load">{{ t('Повторить','Retry') }}</button></div>
    <div v-if="!trader && busy" class="p-loading"></div>
    <div v-if="trader" class="p-layout">
      <section class="p-box p-flow">
        <h2>{{ t('Отзывы','Reviews') }} · {{ trader.positive + trader.negative }}</h2>
        <div v-if="!trader.feedback.length" class="p-empty">
          <ThumbsUp/><span>{{ t('После завершения сделок здесь появятся отзывы.', 'Feedback will appear here after deals close.') }}</span>
        </div>
        <div v-for="(item,index) in trader.feedback" :key="index" class="p-muted-box">
          <div class="p-between"><b class="p-row">
            <ThumbsUp v-if="item.rating==='POSITIVE'" class="p-green"/><ThumbsDown v-else class="p-red"/>@{{ item.nickname }}</b>
            <small>{{ date(item.createdAt) }}</small>
          </div>
          <p v-if="item.comment" class="p-text">{{ item.comment }}</p>
        </div>
        <button v-if="more" class="p-btn" :disabled="busy" @click="load">{{ t('Показать ещё','Load more') }}</button>
      </section>
      <section class="p-box p-flow p-trader">
        <div class="p-person"><span class="p-avatar">{{ trader.nickname.slice(0,2).toUpperCase() }}</span>
          <div><h2>@{{ trader.nickname }}</h2><small>{{ t('В AEON с','Joined') }} {{ new Date(trader.createdAt).toLocaleDateString(locale) }}</small></div>
        </div>
        <div class="p-caption">{{ t('Доля завершённых сделок','Completion rate') }}</div>
        <strong class="p-big">{{ trader.completed + trader.cancelled ? (trader.completed / (trader.completed + trader.cancelled)).toLocaleString(locale,{style:'percent',maximumFractionDigits:1}) : '—' }}</strong>
        <dl class="p-info">
          <dt>{{ t('Уровень KYC','KYC level') }}</dt><dd>{{ trader.kycLevel }}</dd>
          <dt>{{ t('Завершено','Completed') }}</dt><dd>{{ trader.completed }}</dd>
          <dt>{{ t('Отменено','Cancelled') }}</dt><dd>{{ trader.cancelled }}</dd>
          <dt>{{ t('Положительных','Positive') }}</dt><dd class="p-green">{{ trader.positive }}</dd>
          <dt>{{ t('Отрицательных','Negative') }}</dt><dd class="p-red">{{ trader.negative }}</dd>
        </dl>
      </section>
    </div>
  </div>
</template>
