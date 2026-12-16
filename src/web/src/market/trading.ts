import { computed, ref, onBeforeUnmount, watch } from 'vue'
import { api, ApiError, lang, me, post, t } from '../api'

export type Method = 'SBP'|'BANK_CARD'|'CASH'
export type Side = 'BUY'|'SELL'
export type OfferStatus = 'ACTIVE'|'PAUSED'|'BLOCKED'|'CLOSED'
export type DealStatus = 'ESCROW_LOCKED'|'PAYMENT_SENT'|'COMPLETED'|'CANCELLED'|'DISPUTE'
export type Rating = 'POSITIVE'|'NEGATIVE'
export type Resolution = 'RELEASE_TO_BUYER'|'REFUND_TO_SELLER'

export interface Funds { available:number; locked:number; symbol:string; canClaim:boolean; canRequestDeposit:boolean }
export interface Entry {
  journalId:string; operation:string; amount:number; balanceAfter:number
  createdAt:string; description:string; dealId?:string
}
export interface Offer {
  offerId:string; ownerId:string; nickname:string; kycLevel:number; side:Side; price:number; totalAmount:number
  availableAmount:number; minOrderFiat:number; maxOrderFiat:number; paymentWindowMin:number
  method:Method; terms:string; status:OfferStatus; positive:number; negative:number; createdAt:string
}
export interface Deal {
  dealId:string; dealNumber:number; offerId:string; buyerId:string; sellerId:string
  buyerNickname:string; sellerNickname:string; amount:number; price:number; fiatAmount:number
  method:Method; status:DealStatus; createdAt:string; paymentDeadlineAt:string
  cancelReason?:string; paidAt?:string; completedAt?:string
}
export interface DealRoom extends Deal {
  terms:string; details:string
  messages:{messageId:string;senderId:string;nickname:string;body:string;createdAt:string;attachment?:{name:string;size:number}|null}[]
  feedback:{authorId:string;rating:Rating;comment:string}[]
  dispute:null|{openedBy:string;description:string;resolution?:Resolution;resolutionComment?:string;openedAt:string}
  history:{toStatus:DealStatus|'CREATED';createdAt:string}[]
}

export const canArbitrate = computed(() => ['ADMIN','ARBITER'].includes(me.value?.role || ''))
export const methods = computed<Record<Method,string>>(() => ({
  SBP:t('СБП','SBP'), BANK_CARD:t('Банковская карта','Bank card'), CASH:t('Наличные','Cash')
}))
export const states = computed<Record<DealStatus|OfferStatus|'CREATED',string>>(() => ({
  CREATED:t('Создана','Created'),
  ACTIVE:t('Опубликовано','Published'), PAUSED:t('На паузе','Paused'),
  BLOCKED:t('Заблокировано','Blocked'), CLOSED:t('Закрыто','Closed'),
  ESCROW_LOCKED:t('Средства в эскроу','Funds in escrow'), PAYMENT_SENT:t('Оплата отправлена','Payment sent'),
  COMPLETED:t('Завершена','Completed'), CANCELLED:t('Отменена','Cancelled'), DISPUTE:t('Спор','Dispute')
}))
export const openDeal = (deal:Deal) => !['COMPLETED','CANCELLED'].includes(deal.status)
export const isBuyer = (deal:Deal) => deal.buyerId === me.value?.userId
export const isSeller = (deal:Deal) => deal.sellerId === me.value?.userId
export const locale = computed(() => lang.value === 'ru' ? 'ru-RU' : 'en-US')
export const rub = (n:number) => n.toLocaleString(locale.value, {maximumFractionDigits:2}) + ' ₽'
export const eth = (n:number) => n.toLocaleString(locale.value, {maximumFractionDigits:8}) + ' ETH'
// Replicate the server's decimal rounding to the nearest kopeck at 8 ETH decimals.
export function quote(amount:number, price:number) {
  if (!(amount > 0 && amount <= 1e6 && price > 0 && price <= 1e9)) return 0
  const units = BigInt(Math.round(amount * 1e8))
  const kopecks = BigInt(Math.round(price * 100))
  return Number((units * kopecks + 50000000n) / 100000000n) / 100
}
export const date = (d:string) => new Date(d).toLocaleString(locale.value, {day:'2-digit', month:'short', hour:'2-digit', minute:'2-digit'})
export const clock = (d:string) => new Date(d).toLocaleTimeString(locale.value, {hour:'2-digit', minute:'2-digit'})
export const timeLeft = (d:string, now:number) => {
  const s = Math.max(0, Math.ceil((Date.parse(d) - now)/1000))
  return [Math.floor(s/60),s%60].map(n => String(n).padStart(2, '0')).join(':')
}
export const errorText = (e:unknown) => e instanceof ApiError ? e.message :
  t('Нет связи с сервером. Проверьте подключение и повторите запрос.', 'Server unavailable. Check your connection and retry.')

// Keep the same request ID when retrying after an ambiguous response.
export function idempotentAction<T = void>() {
  let payload = '', requestId = ''
  return async (path:string, body:object) => {
    const key = path + JSON.stringify(body, (name,value) => name === 'code' ? undefined : value)
    if (key !== payload) {
      requestId = crypto.randomUUID()
      payload = key
    }
    const result = await post<T>(path, { ...body, requestId })
    payload = ''
    return result
  }
}

// Only the most recent response may update a list after changing filters or routes.
export function useList<T>(path:() => string) {
  const items = ref<T[]>([]) as import('vue').Ref<T[]>
  const loading = ref(false)
  const more = ref(false)
  const extending = ref(false)
  const error = ref('')
  let version = 0
  let timer:ReturnType<typeof setTimeout>
  async function reload(silent = false, extend = false) {
    clearTimeout(timer)
    const current = ++version
    if (!silent) loading.value = true
    extending.value = extend
    try {
      const base = path()
      const wanted = extend ? items.value.length + 25 : Math.max(25, items.value.length)
      const result:T[] = []
      while (result.length <= wanted) {
        const limit = Math.min(200, wanted + 1 - result.length)
        const chunk = await api<T[]>(base + (base.includes('?') ? '&' : '?') + 'offset=' + result.length + '&limit=' + limit)
        if (version !== current) return
        result.push(...chunk)
        if (chunk.length < limit) break
      }
      if (current === version) {
        more.value = result.length > wanted
        items.value = result.slice(0, wanted)
        error.value = ''
      }
    } catch (e) {
      if (current === version) error.value = errorText(e)
    } finally {
      if (current === version) {
        loading.value = false
        extending.value = false
      }
    }
  }
  watch(path, () => {
    ++version
    items.value = []
    more.value = false
    clearTimeout(timer)
    loading.value = true
    timer = setTimeout(() => reload(), 180)
  }, {immediate:true})
  const interval = setInterval(() => {
    if (!document.hidden && !loading.value && !extending.value) void reload(true)
  }, 30000)
  onBeforeUnmount(() => { ++version; clearTimeout(timer); clearInterval(interval) })
  return { items, loading, error, reload, more, extending, loadMore:() => reload(true, true) }
}
