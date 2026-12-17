<script setup lang="ts">
import { useRoute } from 'vue-router'
import { computed, ref, watch } from 'vue'
import { Bell, ChevronRight, Fingerprint, ShieldCheck, UserRound, Globe2, SunMoon, CheckCheck } from 'lucide-vue-next'
import { api, post, me, notify, theme, refreshMe } from '../api'
import { t, lang } from '../i18n'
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
    notify(t('requestSubmitted'))
  })
}
function rename(){
  run(async()=>{
    await api('/me',{method:'PATCH', body:JSON.stringify({nickname:nickname.value})})
    await refreshMe()
    notify(t('changesSaved'))
  })
}
</script>
<template>
  <Security v-if="path.startsWith('/security') || path==='/recovery'" :key="path"/>
  <Analytics v-else-if="path.startsWith('/analytics')"/>
  <Admin v-else-if="path.startsWith('/admin')"/>
  <section v-else-if="path==='/notifications'" class="account">
    <header class="page-head"><h1 class="page-title">{{ t('notifications') }}</h1>
      <button class="btn" :disabled="pending || !me?.unread" @click="read()"><CheckCheck :size="17"/>{{ t('markAllRead') }}</button>
    </header>
    <div class="ac-split">
      <div class="ac-tabs"><button v-for="tab in [false,true]" :key="String(tab)" :class="{active:onlyNew===tab}" @click="onlyNew=tab">{{ tab?t('unread'):t('all') }}</button></div>
      <label class="row" v-if="prefs?.emailAvailable"><input type="checkbox" :checked="prefs.emailEnabled" :disabled="pending" @change="toggleEmail"/>{{t('sendEmailAlerts')}}</label>
    </div>
    <div class="panel">
      <div v-if="!filtered.length" class="ac-empty"><Bell/><p>{{ pending?t('loading'):t('noNotificationsHereYet') }}</p></div>
      <article v-for="n in filtered" :key="n.notificationId" class="ac-line">
        <span class="ac-icon" :class="{unread:!n.readAt}"><component :is="n.kind==='SECURITY'?ShieldCheck:Bell" :size="19"/></span>
        <div class="ac-grow"><b>{{ message(n.title) }}</b><p>{{message(n.body)}}</p><small>{{when(n.createdAt)}}</small>
          <RouterLink v-if="n.kind==='P2P' && n.resourceId" :to="'/p2p/deals/'+n.resourceId" @click="read(n.notificationId)">{{t('openDeal')}} →</RouterLink>
        </div>
        <button class="icon-btn" v-if="!n.readAt" :aria-label="t('markRead')" @click="read(n.notificationId)"><CheckCheck :size="18"/></button>
      </article>
    </div>
  </section>
  <section v-else-if="me" class="account">
    <h1 class="page-title">{{t('profile')}}</h1>
    <div class="ac-grid">
      <section class="panel ac-flow">
        <div class="ac-line ac-first"><span class="ac-avatar">{{me.nickname.slice(0,2).toUpperCase()}}</span>
          <div class="ac-grow"><h2>{{me.nickname}}</h2><p>{{me.email}}</p></div>
        </div>
        <form class="ac-flow" @submit.prevent="rename">
          <label class="field">{{t('p2pNickname')}}<input v-model.trim="nickname" required maxlength="32" pattern="[a-zA-Z0-9_]{3,32}" :disabled="me.isDemo"/></label>
          <button v-if="!me.isDemo" class="btn btn-primary" :disabled="pending||nickname===me.nickname">{{t('save')}}</button>
          <small v-else>{{t('demoProfileNameAndSignInSettingsAreFixed')}}</small>
        </form>
        <div class="ac-line"><Globe2 :size="18"/><span class="ac-grow">{{t('language')}}</span><select v-model="lang"><option value="ru">Русский</option><option value="en">English</option></select></div>
        <div class="ac-line"><SunMoon :size="18"/><span class="ac-grow">{{t('theme')}}</span><select v-model="theme"><option value="dark">{{t('dark')}}</option><option value="light">{{t('light')}}</option></select></div>
        <RouterLink class="ac-line" to="/security"><Fingerprint :size="20"/><b class="ac-grow">{{t('security')}}</b><ChevronRight :size="18"/></RouterLink>
        <RouterLink class="ac-line" to="/p2p/payment-details"><ShieldCheck :size="20"/><b class="ac-grow">{{t('paymentDetails')}}</b><ChevronRight :size="18"/></RouterLink>
        <small v-if="prefs?.termsAcceptedAt">{{t('practicePlatformTerms')}} · {{prefs.termsVersion}} · {{when(prefs.termsAcceptedAt)}}</small>
      </section>
      <section class="panel ac-flow">
        <span class="ac-icon unread"><UserRound :size="21"/></span>
        <h2>{{t('profileVerification')}}</h2>
        <p>{{t('practiceApplicationForLevel1UseAFictionalName')}}</p>
        <b v-if="me.kycLevel" class="ac-good">{{t('verifiedLevel')}} {{me.kycLevel}}</b>
        <p v-else-if="history[0]?.status==='PENDING'">{{t('underReviewSince')}} {{when(history[0].createdAt)}}</p>
        <form v-else class="ac-flow" @submit.prevent="submit">
          <p v-if="history[0]?.reason">{{t('reasonForRejection')}} · {{history[0].reason}}</p>
          <label class="field">{{t('fullName')}}<input v-model.trim="name" required minlength="3" maxlength="150" autocomplete="off"/></label>
          <label class="field">{{t('countryCode')}}<input v-model.trim="country" required pattern="[a-zA-Z]{2}" maxlength="2"/></label>
          <button class="btn btn-primary" :disabled="pending">{{t('submitForReview')}}</button>
        </form>
      </section>
    </div>
  </section>
</template>
