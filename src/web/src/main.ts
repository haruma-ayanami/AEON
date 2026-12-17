import { createApp } from 'vue'
import { createRouter, createWebHashHistory } from 'vue-router'
import App from './App.vue'
import { i18n } from './i18n'
import { VueQueryPlugin } from '@tanstack/vue-query'
import { queryClient } from './queryClient'
import { hasSession, me, notify, refreshMe } from './api'
import { t } from './i18n'
import './styles.css'

const auth = () => import('./Auth.vue')
const wallet = () => import('./Wallet.vue')
const account = () => import('./account/Account.vue')
const market = () => import('./market/Market.vue')
const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', redirect: '/wallet' },
    ...['login', 'register', 'confirm'].map(name => ({ path: '/' + name, component: auth, meta: { guest: true } })),
    { path: '/recovery', component: account, meta: { guest: true } },
    { path: '/recovery-codes', component: () => import('./account/RecoveryCodes.vue'), meta: { guest: true } },
    ...(import.meta.env.VITE_NATIVE_CHAINS_ENABLED==='true' ? [{ path: '/native', component: () => import('./native/NativeWallet.vue') }] : []),
    ...['wallet', 'history', 'send', 'receive'].map(name => ({ path: '/' + name, component: wallet })),
    ...['profile', 'security', 'notifications', 'analytics', 'admin'].map(name => ({
      path: '/' + name + '/:pathMatch(.*)*', component: account,
    })),
    { path: '/p2p/:pathMatch(.*)*', component: market },
    { path: '/:pathMatch(.*)*', redirect: '/wallet' },
  ],
  scrollBehavior: () => ({ top: 0 }),
})

router.beforeEach(async to => {
  if (!me.value && hasSession()) {
    try { await refreshMe() }
    catch (e) { if (hasSession()) notify((e as Error).message, true) }
  }
  if (!me.value && !to.meta.guest) return { path: '/login', query: { next: to.fullPath } }
  if (me.value && to.meta.guest) return '/wallet'
  if (to.path.startsWith('/admin') && me.value?.role !== 'ADMIN') {
    notify(t('accessDenied'), true)
    return '/wallet'
  }
})

createApp(App).use(i18n).use(VueQueryPlugin, { queryClient }).use(router).mount('#app')
