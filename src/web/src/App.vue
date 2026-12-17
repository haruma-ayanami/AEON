<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useDocumentVisibility, useEventListener, useIntervalFn, useOnline } from '@vueuse/core'
import { useRoute, useRouter } from 'vue-router'
import { ArrowLeftRight, Bell, ChartNoAxesCombined, CircleAlert, CircleCheck, CircleHelp, Gavel, History, LogOut, Menu, Settings, ShieldCheck, UserRound, Wallet, X } from 'lucide-vue-next'
import { logout, me, notify, post, refreshMe, signIn, toast, type TokenPair } from './api'
import { lang, t } from './i18n'
import Brand from './components/Brand.vue'
import Preferences from './components/Preferences.vue'
import Globe from './components/Globe.vue'
import Search from './components/Search.vue'

const route = useRoute()
const router = useRouter()
const switching = ref(false)
async function switchDemo(account:string) {
  if(switching.value || me.value?.nickname===account)return
  switching.value=true
  try {
    const tokens=await post<TokenPair>('/auth/demo',{account})
    await signIn(tokens)
    menu.value=false
    await router.replace('/wallet')
  } catch(e) { notify((e as Error).message,true) }
  finally { switching.value=false }
}
const menu = ref(false)
const help = ref<HTMLDialogElement>()
const nav = computed(() => [
  { to: '/wallet', name: t('wallet'), icon: Wallet },
  ...(import.meta.env.VITE_NATIVE_CHAINS_ENABLED==='true' ? [{ to: '/native', name: t('bitcoinSolana'), icon: Wallet }] : []),
  { to: '/history', name: t('history'), icon: History },
  { to: '/p2p', name: t('p2pMarket2'), icon: ArrowLeftRight },
  { to: '/analytics', name: t('analytics'), icon: ChartNoAxesCombined },
  { to: '/notifications', name: t('notifications'), icon: Bell },
  { to: '/profile', name: t('profile'), icon: UserRound },
  { to: '/security', name: t('security'), icon: ShieldCheck },
  ...(me.value?.role === 'ADMIN' ? [{ to: '/admin', name: t('admin'), icon: Settings }] : []),
  ...(me.value && ['ARBITER', 'ADMIN'].includes(me.value.role)
    ? [{ to: '/p2p/arbitration', name: t('arbitration'), icon: Gavel }] : []),
])
const active = computed(() => {
  if (['/receive', '/send'].includes(route.path)) return '/wallet'
  return [...nav.value].reverse().find(item => route.path === item.to || route.path.startsWith(item.to + '/'))?.to
})
watch([() => route.path, lang], () => {
  menu.value = false
  document.title = (nav.value.find(item => item.to === active.value)?.name ?? t('signIn2')) + ' · AEON'
}, { immediate: true })
const online = useOnline()
const visibility = useDocumentVisibility()
const offline = computed(() => !online.value)
function closeMenu(event: KeyboardEvent) { if (event.key === 'Escape') menu.value = false }
useEventListener(window, 'keydown', closeMenu)
useIntervalFn(() => {
  if (me.value && visibility.value === 'visible' && online.value) refreshMe().catch(() => {})
}, 60000)
</script>
<template>
  <div v-if="offline" role="alert" class="offline">{{ t('youAreOffline') }}</div>
  <div v-if="route.meta.guest" class="welcome">
    <section class="intro">
      <div class="intro-top"><Brand/><Preferences/></div>
      <Globe/>
      <div class="intro-copy">
        <p class="eyebrow">{{ t('walletP2pAnalytics') }}</p>
        <h2>{{ t('allYourAssetsInOnePlace') }}</h2>
        <p>{{ t('walletP2pAndAnalyticsInATestEnvironmentAll') }}</p>
      </div>
    </section>
    <main class="auth-main"><RouterView /></main>
  </div>
  <div v-else-if="me" class="shell">
    <button class="nav-overlay" v-if="menu" :aria-label="t('close')" @click="menu=false"/>
    <aside class="sidebar" :class="{ opened: menu }">
      <div class="sidebar-top"><RouterLink to="/wallet" @click="menu=false"><Brand/></RouterLink>
        <button class="icon-btn mobile" @click="menu=false" :aria-label="t('close')"><X/></button>
      </div>
      <nav>
        <RouterLink v-for="item in nav" :key="item.to" :to="item.to" :class="{selected: active === item.to}"
          @click="menu=false">
          <component :is="item.icon" :size="19"/> {{ item.name }}
          <span v-if="item.to === '/notifications' && me.unread" class="nav-unread">{{ me.unread }}</span>
        </RouterLink>
      </nav>
      <div class="nav-end">
        <div v-if="me.isDemo" class="demo-switch">
          <small>{{t('demoParticipant')}}</small>
          <div class="row"><button v-for="name in ['Alice','Bob','Admin']" :key="name" class="btn"
            :class="{'btn-primary':me.nickname===name.toLowerCase()}" :disabled="switching"
            @click="switchDemo(name.toLowerCase())">{{name}}</button></div>
        </div>
        <div class="network-info">
          <span class="test-label">{{ t('testnet') }}</span>
          <p>{{ t('useTestAssetsOnly') }}</p>
        </div>
        <button class="help-btn" @click="help?.showModal()"><CircleHelp :size="18"/>{{ t('help') }}</button>
        <div class="user-chip">
          <RouterLink to="/profile" @click="menu=false">
            <span class="avatar">{{ me.nickname.slice(0,2).toUpperCase() }}</span>
            <span class="identity"><b>{{ me.nickname }}</b><small>{{ me.email }}</small></span>
          </RouterLink>
          <button class="icon-btn" :aria-label="t('signOut')" @click="logout"><LogOut :size="17"/></button>
        </div>
      </div>
    </aside>
    <div class="workspace">
      <header class="topbar">
        <button class="icon-btn mobile" @click="menu=true" :aria-label="t('menu')"><Menu :size="20"/></button>
        <RouterLink to="/wallet" class="mobile"><Brand/></RouterLink>
        <span class="test-label" :title="t('testnet')">{{ me.isDemo ? t('demoP2p') : t('testNetworks') }}</span>
        <Search :nav="nav"/>
        <Preferences/>
        <RouterLink class="icon-btn bell" to="/notifications" :aria-label="t('notifications')"><Bell :size="19"/><i v-if="me.unread"/></RouterLink>
      </header>
      <main class="content"><RouterView :key="me.userId"/></main>
    </div>
    <dialog ref="help" class="panel help-dialog">
      <div class="page-head"><h2>{{ t('usingAeon') }}</h2><button class="icon-btn" :aria-label="t('close')" @click="help?.close()"><X/></button></div>
      <p>{{ t('chooseATestNetworkCreateAWalletAndConfirm') }}</p>
      <p>{{ t('balancesUpdateAfterBlockFinalizationHistoryIncludesDirectTransfers') }}</p>
      <p>{{ t('p2pDealsUseASeparatePracticeAccountDoNot') }}</p>
    </dialog>
  </div>
  <div v-else class="splash"><Brand/></div>
  <button v-if="toast" class="toast" :class="{ failure: toast.error }" role="status" @click="toast = null">
    <CircleAlert v-if="toast.error"/><CircleCheck v-else/>{{ toast.message }}<X :size="16"/>
  </button>
</template>
