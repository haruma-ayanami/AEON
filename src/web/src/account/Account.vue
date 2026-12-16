<script setup lang="ts">
import { useRoute } from 'vue-router'
import { computed, ref, watch } from 'vue'
import { Bell, ChevronRight, Fingerprint, ShieldCheck, UserRound, Globe2, SunMoon, CheckCheck } from 'lucide-vue-next'
import { api, post, me, t, notify, lang, theme, refreshMe } from '../api'
import Security from './Security.vue'
import Analytics from './Analytics.vue'
import Admin from './Admin.vue'
import './account.css'

interface Alert {notificationId:string;kind:string;title:string;body:string;createdAt:string;readAt?:string;resourceId?:string}
interface Verification {status:string;reason?:string;createdAt:string}
const path = computed(() => route.path)
const route = useRoute()
const nickname = ref(me.value?.nickname ?? '')
const name = ref(''), country = ref('RU')
const notices = ref<Alert[]>([]), history = ref<Verification[]>([])
const prefs = ref<{termsAcceptedAt?:string;termsVersion?:string;emailEnabled:boolean;emailAvailable:boolean}>()
const pending = ref(false), onlyNew = ref(false)
const filtered = computed(() => notices.value.filter(n => !onlyNew.value || !n.readAt))
const when = (date:string) => new Date(date).toLocaleString(lang.value,{dateStyle:'medium',timeStyle:'short'})
const message = (value:string) => value.replace(/(-?\d+)\.(\d+)(?=\s+(?:ETH|BTC|SOL)\b)/g,
  (_,whole:string,fraction:string) => whole+(fraction.replace(/0+$/,'') ? (lang.value==='ru'?',':'.')+fraction.replace(/0+$/,'') : ''))
async function run(action:()=>Promise<void>){
  pending.value = true
  try { await action() } catch(e) { notify((e as Error).message,true) }
  finally { pending.value=false }
}
async function load(){
  if(path.value.startsWith('/profile') || path.value==='/notifications') prefs.value=await api('/preferences')
  if(path.value === '/notifications') notices.value = await api('/notifications')
  if(path.value.startsWith('/profile')) history.value = await api('/kyc')
}
function toggleEmail(){
  run(async()=>{
    await post('/preferences',{enabled:!prefs.value?.emailEnabled})
    prefs.value=await api('/preferences')
  })
}
watch(path,()=>run(load),{immediate:true})
function read(id?:string) {
  return run(async()=>{
    await post('/notifications/read'+(id?'?id='+id:''))
    await Promise.all([load(),refreshMe()])
  })
}
function submit(){
  run(async()=>{
    await post('/kyc',{name:name.value,country:country.value.toUpperCase()})
    name.value=''
    await load()
    notify(t('Заявка отправлена','Request submitted'))
  })
}
function rename(){
  run(async()=>{
    await api('/me',{method:'PATCH', body:JSON.stringify({nickname:nickname.value})})
    await refreshMe()
    notify(t('Изменения сохранены','Changes saved'))
  })
}
</script>
<template>
  <Security v-if="path.startsWith('/security') || path==='/recovery'" :key="path"/>
  <Analytics v-else-if="path.startsWith('/analytics')"/>
  <Admin v-else-if="path.startsWith('/admin')"/>
  <section v-else-if="path==='/notifications'" class="account">
    <header class="page-head"><h1 class="page-title">{{ t('Уведомления','Notifications') }}</h1>
      <button class="btn" :disabled="pending || !me?.unread" @click="read()"><CheckCheck :size="17"/>{{ t('Прочитать все','Mark all read') }}</button>
    </header>
    <div class="ac-split">
      <div class="ac-tabs"><button v-for="tab in [false,true]" :key="String(tab)" :class="{active:onlyNew===tab}" @click="onlyNew=tab">{{ tab?t('Новые','Unread'):t('Все','All') }}</button></div>
      <label class="row" v-if="prefs?.emailAvailable"><input type="checkbox" :checked="prefs.emailEnabled" :disabled="pending" @change="toggleEmail"/>{{t('Дублировать на почту','Send email alerts')}}</label>
    </div>
    <div class="panel">
      <div v-if="!filtered.length" class="ac-empty"><Bell/><p>{{ pending?t('Загрузка…','Loading…'):t('Здесь пока нет уведомлений','No notifications here yet') }}</p></div>
      <article v-for="n in filtered" :key="n.notificationId" class="ac-line">
        <span class="ac-icon" :class="{unread:!n.readAt}"><component :is="n.kind==='SECURITY'?ShieldCheck:Bell" :size="19"/></span>
        <div class="ac-grow"><b>{{ message(n.title) }}</b><p>{{message(n.body)}}</p><small>{{when(n.createdAt)}}</small>
          <RouterLink v-if="n.kind==='P2P' && n.resourceId" :to="'/p2p/deals/'+n.resourceId" @click="read(n.notificationId)">{{t('К сделке','Open deal')}} →</RouterLink>
        </div>
        <button class="icon-btn" v-if="!n.readAt" :aria-label="t('Прочитано','Mark read')" @click="read(n.notificationId)"><CheckCheck :size="18"/></button>
      </article>
    </div>
  </section>
  <section v-else-if="me" class="account">
    <h1 class="page-title">{{t('Профиль','Profile')}}</h1>
    <div class="ac-grid">
      <section class="panel ac-flow">
        <div class="ac-line ac-first"><span class="ac-avatar">{{me.nickname.slice(0,2).toUpperCase()}}</span>
          <div class="ac-grow"><h2>{{me.nickname}}</h2><p>{{me.email}}</p></div>
        </div>
        <form class="ac-flow" @submit.prevent="rename">
          <label class="field">{{t('Имя в P2P','P2P nickname')}}<input v-model.trim="nickname" required maxlength="32" pattern="[a-zA-Z0-9_]{3,32}" :disabled="me.isDemo"/></label>
          <button v-if="!me.isDemo" class="btn btn-primary" :disabled="pending||nickname===me.nickname">{{t('Сохранить','Save')}}</button>
          <small v-else>{{t('Учебный профиль. Имя и параметры входа закреплены.','Demo profile. Name and sign-in settings are fixed.')}}</small>
        </form>
        <div class="ac-line"><Globe2 :size="18"/><span class="ac-grow">{{t('Язык','Language')}}</span><select v-model="lang"><option value="ru">Русский</option><option value="en">English</option></select></div>
        <div class="ac-line"><SunMoon :size="18"/><span class="ac-grow">{{t('Тема','Theme')}}</span><select v-model="theme"><option value="dark">{{t('Тёмная','Dark')}}</option><option value="light">{{t('Светлая','Light')}}</option></select></div>
        <RouterLink class="ac-line" to="/security"><Fingerprint :size="20"/><b class="ac-grow">{{t('Безопасность','Security')}}</b><ChevronRight :size="18"/></RouterLink>
        <RouterLink class="ac-line" to="/p2p/payment-details"><ShieldCheck :size="20"/><b class="ac-grow">{{t('Реквизиты оплаты','Payment details')}}</b><ChevronRight :size="18"/></RouterLink>
        <small v-if="prefs?.termsAcceptedAt">{{t('Условия учебной платформы','Practice platform terms')}} · {{prefs.termsVersion}} · {{when(prefs.termsAcceptedAt)}}</small>
      </section>
      <section class="panel ac-flow">
        <span class="ac-icon unread"><UserRound :size="21"/></span>
        <h2>{{t('Проверка профиля','Profile verification')}}</h2>
        <p>{{t('Учебная заявка на уровень 1. Используйте вымышленное имя. Данные увидит администратор.','Practice application for level 1. Use a fictional name. An administrator reviews the details.')}}</p>
        <b v-if="me.kycLevel" class="ac-good">{{t('Подтверждён уровень','Verified level')}} {{me.kycLevel}}</b>
        <p v-else-if="history[0]?.status==='PENDING'">{{t('На проверке с','Under review since')}} {{when(history[0].createdAt)}}</p>
        <form v-else class="ac-flow" @submit.prevent="submit">
          <p v-if="history[0]?.reason">{{t('Причина отказа','Reason for rejection')}} · {{history[0].reason}}</p>
          <label class="field">{{t('Имя и фамилия','Full name')}}<input v-model.trim="name" required minlength="3" maxlength="150" autocomplete="off"/></label>
          <label class="field">{{t('Код страны','Country code')}}<input v-model.trim="country" required pattern="[a-zA-Z]{2}" maxlength="2"/></label>
          <button class="btn btn-primary" :disabled="pending">{{t('Отправить заявку','Submit for review')}}</button>
        </form>
      </section>
    </div>
  </section>
</template>
