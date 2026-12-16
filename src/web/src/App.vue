<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ArrowLeftRight, Bell, ChartNoAxesCombined, CircleAlert, CircleCheck, CircleHelp, Gavel, History, LogOut, Menu, Settings, ShieldCheck, UserRound, Wallet, X } from 'lucide-vue-next'
import { lang, logout, me, notify, post, refreshMe, signIn, t, toast, type TokenPair } from './api'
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
  { to: '/wallet', name: t('Кошелёк', 'Wallet'), icon: Wallet },
  ...(import.meta.env.VITE_NATIVE_CHAINS_ENABLED==='true' ? [{ to: '/native', name: t('Bitcoin · Solana', 'Bitcoin · Solana'), icon: Wallet }] : []),
  { to: '/history', name: t('История', 'History'), icon: History },
  { to: '/p2p', name: t('P2P-рынок', 'P2P market'), icon: ArrowLeftRight },
  { to: '/analytics', name: t('Аналитика', 'Analytics'), icon: ChartNoAxesCombined },
  { to: '/notifications', name: t('Уведомления', 'Notifications'), icon: Bell },
  { to: '/profile', name: t('Профиль', 'Profile'), icon: UserRound },
  { to: '/security', name: t('Безопасность', 'Security'), icon: ShieldCheck },
  ...(me.value?.role === 'ADMIN' ? [{ to: '/admin', name: t('Управление', 'Admin'), icon: Settings }] : []),
  ...(me.value && ['ARBITER', 'ADMIN'].includes(me.value.role)
    ? [{ to: '/p2p/arbitration', name: t('Арбитраж', 'Arbitration'), icon: Gavel }] : []),
])
const active = computed(() => {
  if (['/receive', '/send'].includes(route.path)) return '/wallet'
  return [...nav.value].reverse().find(item => route.path === item.to || route.path.startsWith(item.to + '/'))?.to
})
watch([() => route.path, lang], () => {
  menu.value = false
  document.title = (nav.value.find(item => item.to === active.value)?.name ?? t('Вход','Sign in')) + ' · AEON'
}, { immediate: true })
const offline = ref(!navigator.onLine)
function connection() { offline.value = !navigator.onLine }
function closeMenu(event: KeyboardEvent) { if (event.key === 'Escape') menu.value = false }
let poll = 0
onMounted(() => {
  window.addEventListener('keydown', closeMenu)
  window.addEventListener('offline', connection)
  window.addEventListener('online', connection)
  poll = window.setInterval(() => {
    if (me.value && !document.hidden && !offline.value) refreshMe().catch(() => {})
  }, 60000)
})
onUnmounted(() => {
  window.removeEventListener('keydown', closeMenu)
  window.removeEventListener('offline', connection)
  window.removeEventListener('online', connection)
  clearInterval(poll)
})
</script>
<template>
  <div v-if="offline" role="alert" class="offline">{{ t('Нет подключения к сети', 'You are offline') }}</div>
  <div v-if="route.meta.guest" class="welcome">
    <section class="intro">
      <div class="intro-top"><Brand/><Preferences/></div>
      <Globe/>
      <div class="intro-copy">
        <p class="eyebrow">{{ t('Кошелёк · P2P · Аналитика','Wallet · P2P · Analytics') }}</p>
        <h2>{{ t('Все ваши активы в одной системе', 'All your assets in one place') }}</h2>
        <p>{{ t('Кошелёк, P2P и аналитика в тестовой среде. Здесь используются только тестовые активы.', 'Wallet, P2P and analytics in a test environment. All assets here are for testing only.') }}</p>
      </div>
    </section>
    <main class="auth-main"><RouterView /></main>
  </div>
  <div v-else-if="me" class="shell">
    <button class="nav-overlay" v-if="menu" :aria-label="t('Закрыть', 'Close')" @click="menu=false"/>
    <aside class="sidebar" :class="{ opened: menu }">
      <div class="sidebar-top"><RouterLink to="/wallet" @click="menu=false"><Brand/></RouterLink>
        <button class="icon-btn mobile" @click="menu=false" :aria-label="t('Закрыть', 'Close')"><X/></button>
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
          <small>{{t('Участник демонстрации','Demo participant')}}</small>
          <div class="row"><button v-for="name in ['Alice','Bob','Admin']" :key="name" class="btn"
            :class="{'btn-primary':me.nickname===name.toLowerCase()}" :disabled="switching"
            @click="switchDemo(name.toLowerCase())">{{name}}</button></div>
        </div>
        <div class="network-info">
          <span class="test-label">{{ t('Тестовая сеть','Testnet') }}</span>
          <p>{{ t('Используйте только тестовые активы.', 'Use test assets only.') }}</p>
        </div>
        <button class="help-btn" @click="help?.showModal()"><CircleHelp :size="18"/>{{ t('Помощь', 'Help') }}</button>
        <div class="user-chip">
          <RouterLink to="/profile" @click="menu=false">
            <span class="avatar">{{ me.nickname.slice(0,2).toUpperCase() }}</span>
            <span class="identity"><b>{{ me.nickname }}</b><small>{{ me.email }}</small></span>
          </RouterLink>
          <button class="icon-btn" :aria-label="t('Выйти', 'Sign out')" @click="logout"><LogOut :size="17"/></button>
        </div>
      </div>
    </aside>
    <div class="workspace">
      <header class="topbar">
        <button class="icon-btn mobile" @click="menu=true" :aria-label="t('Меню', 'Menu')"><Menu :size="20"/></button>
        <RouterLink to="/wallet" class="mobile"><Brand/></RouterLink>
        <span class="test-label" :title="t('Тестовая сеть','Testnet')">{{ me.isDemo ? t('Демо · P2P', 'Demo · P2P') : t('Тестовые сети','Test networks') }}</span>
        <Search :nav="nav"/>
        <Preferences/>
        <RouterLink class="icon-btn bell" to="/notifications" :aria-label="t('Уведомления', 'Notifications')"><Bell :size="19"/><i v-if="me.unread"/></RouterLink>
      </header>
      <main class="content"><RouterView :key="me.userId"/></main>
    </div>
    <dialog ref="help" class="panel help-dialog">
      <div class="page-head"><h2>{{ t('Как работает AEON', 'Using AEON') }}</h2><button class="icon-btn" :aria-label="t('Закрыть', 'Close')" @click="help?.close()"><X/></button></div>
      <p>{{ t('Выберите тестовую сеть, создайте кошелёк и подтвердите адрес подписью в расширении. Приватные ключи остаются у вас.', 'Choose a test network, create a wallet and confirm its address by signing in your extension. Your keys stay with you.') }}</p>
      <p>{{ t('Баланс и история обновляются после финализации блоков. В историю входят прямые переводы и события зарегистрированных токенов с начала наблюдения.', 'Balances update after block finalization. History includes direct transfers and registered token events since tracking began.') }}</p>
      <p>{{ t('Для сделок P2P используется отдельный учебный счёт. Не переводите реальные деньги.', 'P2P deals use a separate practice account. Do not send real money.') }}</p>
    </dialog>
  </div>
  <div v-else class="splash"><Brand/></div>
  <button v-if="toast" class="toast" :class="{ failure: toast.error }" role="status" @click="toast = null">
    <CircleAlert v-if="toast.error"/><CircleCheck v-else/>{{ toast.message }}<X :size="16"/>
  </button>
</template>
