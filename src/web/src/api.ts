import { ref, watch } from 'vue'
import { t } from './i18n'
import { queryClient } from './queryClient'
import { tokenPairSchema, type TokenPair } from './validation'
export type { TokenPair } from './validation'
export { lang, t } from './i18n'

export interface Profile {
  userId: string
  email: string
  nickname: string
  createdAt: string
  role: 'ADMIN' | 'ARBITER' | 'USER'
  twoFactorEnabled: boolean
  kycLevel: number
  unread: number
  isDemo: boolean
}

export const me = ref<Profile | null>(null)
watch(() => me.value?.userId, () => queryClient.clear(), { flush: 'sync' })
export const theme = ref<'dark' | 'light'>(localStorage.getItem('aeon.theme') === 'light' ? 'light' : 'dark')
watch(theme, value => {
  localStorage.setItem('aeon.theme', value)
  document.documentElement.dataset.theme = value
}, { immediate: true })

export const toast = ref<{message: string; error: boolean} | null>(null)
let timer = 0
export function notify(message: string, error = false) {
  toast.value = { message, error }
  clearTimeout(timer)
  timer = window.setTimeout(() => { toast.value = null }, 4600)
}

export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message)
  }
}

const key = 'aeon.session'
let session: TokenPair | null = null
let generation = 0
try {
  const result = tokenPairSchema.safeParse(JSON.parse(sessionStorage.getItem(key) || 'null'))
  if (result.success) session = result.data
  else sessionStorage.removeItem(key)
}
catch { sessionStorage.removeItem(key) }

function storeSession(value: TokenPair | null) {
  if (value) {
    const result = tokenPairSchema.safeParse(value)
    if (!result.success) throw new ApiError(502, t('invalidSessionResponse'))
    value = result.data
  }
  session = value
  if (value) sessionStorage.setItem(key, JSON.stringify(value))
  else {
    generation++
    me.value = null
    sessionStorage.removeItem(key)
  }
}

async function request<T>(path: string, options: RequestInit, token?: string): Promise<T> {
  const headers = new Headers(options.headers)
  if (token) headers.set('Authorization', 'Bearer ' + token)
  if (typeof options.body === 'string') headers.set('Content-Type', 'application/json')
  let response: Response
  try {
    response = await fetch('/api/v1/' + path.replace(/^\/+/, ''), {
      ...options, headers, cache: 'no-store', signal: options.signal ?? AbortSignal.timeout(30000)
    })
  } catch (e) {
    if (options.signal?.aborted) throw e
    throw new ApiError(0, t('unableToReachTheServerCheckYourConnection'))
  }
  const text = await response.text()
  const data = text && response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : undefined
  if (!response.ok) {
    const fallback = t('requestFailed') + ' (' + response.status + ')'
    const message = response.status === 429
      ? t('tooManyAttemptsPleaseWaitAMinute')
      : data?.detail || data?.message || Object.values(data?.errors ?? {}).flat().join(' ') || data?.title || fallback
    throw new ApiError(response.status, message)
  }
  return (data ?? (text || undefined)) as T
}

let rotating: Promise<string> | undefined
function renew() {
  if (rotating) return rotating
  const old = session
  rotating = request<TokenPair>('/auth/refresh', {
    method: 'POST', body: JSON.stringify({ refreshToken: old?.refreshToken })
  }).then(result => {
    if (session !== old) throw new ApiError(401, t('sessionChanged'))
    storeSession(result)
    return result.accessToken
  }).catch(error => {
    if (session === old && [400, 401, 409].includes(error.status)) expire()
    throw error
  }).finally(() => { rotating = undefined })
  return rotating
}

function expire() {
  storeSession(null)
  location.hash = '#/login'
  notify(t('sessionExpiredPleaseSignInAgain'), true)
}

export async function accessToken(): Promise<string> {
  if (!session) return ''
  return Date.parse(session.expiresAt) - Date.now() <= 30000 ? renew() : session.accessToken
}

export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const anonymous = /^\/?auth\/(options|login|register|demo|confirm|resend)$/.test(path) ||
    /^\/?security\/(recover|reset)$/.test(path)
  const token = anonymous ? '' : await accessToken()
  try {
    return await request<T>(path, options, token)
  } catch (err) {
    if (err instanceof ApiError && err.status === 401 && token && token === session?.accessToken &&
        !path.startsWith('/auth/')) expire()
    throw err
  }
}

export function post<T = void>(path: string, body?: unknown) {
  return api<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) })
}

export async function refreshMe() {
  const start = generation
  const profile = await api<Profile>('/me')
  if (session && generation === start) me.value = profile
}

export async function signIn(tokens: TokenPair) {
  generation++
  storeSession(tokens)
  me.value = null
  try { await refreshMe() }
  catch(error) {
    storeSession(null)
    throw error
  }
}

export const hasSession = () => !!session
export function forgetSession() { storeSession(null) }
export async function logout() {
  try {
    if (session) await post('/auth/logout')
  } catch {
    notify(t('signedOutLocallyTheServerDidNotConfirmRevocation'), true)
  } finally {
    storeSession(null)
    location.hash = '#/login'
  }
}
