<script setup lang="ts">
import { computed, defineAsyncComponent, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { AlertCircle, ArrowRight, Eye, EyeOff, Fingerprint, LoaderCircle, MailCheck, ShieldCheck } from 'lucide-vue-next'
import { api, ApiError, notify, post, signIn, t, type TokenPair } from './api'
import {loginPasskey,passkeysSupported} from './passkeys'
async function passkeyLogin(){
  if(loading.value)return
  loading.value=true
  usingPasskey.value=true
  error.value=''
  try { await signIn(await loginPasskey()); await finishLogin() }
  catch(e){error.value=(e as Error).name==='NotAllowedError'?t('Вход отменён. Попробуйте снова.','Sign-in cancelled. Try again.'):(e as Error).message}
  finally{loading.value=false;usingPasskey.value=false}
}

const route = useRoute()
const router = useRouter()
const register = computed(() => route.path === '/register')
const confirm = computed(() => route.path === '/confirm')
const options = ref({ localMail: false, demo: false })
const loading = ref(false)
const usingPasskey = ref(false)
async function finishLogin(){
  const next=route.query.next
  await router.replace(typeof next==='string' && /^\/[a-z]/.test(next)?next:'/wallet')
}
const email = ref('')
const nickname = ref('')
const password = ref('')
const visible = ref(false)
const code = ref('')
const token = ref('')
const twoFactor = ref(false)
const error = ref('')
const resend = ref(false)
const accounts = ['Alice', 'Bob', 'Admin']
const terms = ref<HTMLDialogElement>()
const acceptedTerms = ref(false)
const recovery = ref(false)
const Security = defineAsyncComponent(async () => {
  await import('./account/account.css')
  return import('./account/Security.vue')
})
const quality = computed(() => {
  const value = password.value
  const groups = [/\p{Lu}/u, /\p{Ll}/u, /\p{N}/u, /[^\p{L}\p{N}]/u].filter(rule => rule.test(value)).length
  if (value.length < 12 || new Set(value).size < 6 || /password|пароль|123456|qwerty/i.test(value)) return 1
  return value.length >= 16 && (groups >= 3 || new Set(value).size >= 12) ? 3 : 2
})

onMounted(async () => {
  try { options.value = await api('/auth/options') }
  catch (e) { error.value = (e as Error).message }
})
watch(() => route.path, () => {
  twoFactor.value = visible.value = resend.value = false
  acceptedTerms.value = recovery.value = false
  error.value = token.value = code.value = ''
  if (route.path !== '/confirm') password.value = ''
})

async function login(account?: string) {
  const tokens = account ? await post<TokenPair>('/auth/demo', { account })
    : await post<TokenPair>('/auth/login', { email: email.value, password: password.value, code: code.value || null })
  await signIn(tokens)
  await finishLogin()
}
async function submit(account?: string) {
  if (loading.value) return
  loading.value = true
  error.value = ''
  try {
    if (account) await login(account)
    else if (register.value) {
      if (!acceptedTerms.value) return
      await post('/auth/register', { email:email.value, nickname:nickname.value, password:password.value, acceptedTerms:true })
      await router.push('/confirm')
    } else if (confirm.value && resend.value) {
      await post('/auth/resend', { email:email.value, password:password.value })
      resend.value = false
      notify(t('Проверьте почту', 'Check your email'))
    } else if (confirm.value) {
      await post('/auth/confirm', { token:token.value.trim() })
      await router.replace('/login')
      notify(t('Почта подтверждена. Теперь можно войти.', 'Email confirmed. You can now sign in.'))
    } else await login()
  } catch (e) {
    const status = e instanceof ApiError ? e.status : 0
    if (!account && status === 403 && !register.value && !confirm.value) {
      twoFactor.value = true
      code.value = ''
    } else if (status === 401) error.value = twoFactor.value
      ? t('Неверный код или данные для входа.', 'Invalid code or credentials.')
      : t('Проверьте почту, пароль и подтверждение аккаунта.', 'Check your email, password and account confirmation.')
    else if (status === 400 && confirm.value) error.value = t('Неверный или просроченный код.', 'Invalid or expired code.')
    else if (status === 409 && register.value) error.value = t('Почта или никнейм уже заняты.', 'Email or nickname already in use.')
    else error.value = (e as Error).message
  } finally { loading.value = false }
}
</script>

<template>
  <Security v-if="recovery" inline-recovery :initial-email="email" @close="recovery=false;password=''"/>
  <div v-else class="auth-box">
    <span class="test-label">{{ t('Тестовая сеть', 'Testnet') }}</span>
    <h1>{{ register ? t('Создать аккаунт','Create account') : confirm ? t('Подтвердите почту','Confirm your email') :
      twoFactor ? t('Подтвердите вход', 'Verify sign-in') : t('Вход','Sign in') }}</h1>
    <p class="muted" v-if="confirm">
      {{ t('Вставьте код из письма. Он действует 30 минут.', 'Paste the code from your email. It expires in 30 minutes.') }}
      <span v-if="options.localMail" class="local-mail">
        {{ t('Локальные письма сохраняются в папке', 'Local emails are saved in') }}
        <code>%LOCALAPPDATA%\AEON\maildrop</code>
      </span>
    </p>
    <p v-else-if="twoFactor" class="muted">{{ t('Введите 6 цифр из приложения или одноразовый резервный код.', 'Enter 6 digits from your authenticator app or a single-use recovery code.') }}</p>
    <p v-else class="muted">{{ register ? t('Есть аккаунт?', 'Already registered?') : t('Нет аккаунта?', 'No account yet?') }}
      <RouterLink :to="register ? '/login' : '/register'">{{ register ? t('Войти', 'Sign in') : t('Создать', 'Create one') }}</RouterLink>
    </p>
    <form class="stack" :aria-busy="loading" @submit.prevent="submit()">
      <div v-if="error" class="alert" role="alert"><AlertCircle :size="18"/>{{ error }}</div>
      <label v-if="register" class="field">{{ t('Никнейм', 'Nickname') }}
        <input v-model.trim="nickname" autocomplete="nickname" required maxlength="32" pattern="[a-zA-Z0-9_]{3,32}" placeholder="alex_24"/>
        <small>{{ t('3–32 символа: латинские буквы, цифры и _', '3–32 letters, numbers or underscores') }}</small>
      </label>
      <template v-if="!twoFactor && (!confirm || resend)">
        <label class="field">{{ t('Электронная почта', 'Email') }}
          <input v-model.trim="email" type="email" maxlength="254" required autocomplete="username" placeholder="name@example.com"/>
        </label>
        <div class="field">
          <div class="password-caption"><label for="password">{{ t('Пароль','Password') }}</label>
            <a v-if="!register && !confirm" href="#/recovery" @click.exact.prevent="recovery=true">{{ t('Забыли пароль?', 'Forgot password?') }}</a>
          </div>
          <div class="password-wrap">
            <input id="password" v-model="password" :type="visible ? 'text' : 'password'" required
              :minlength="register ? 12 : 1" maxlength="128" :autocomplete="register ? 'new-password' : 'current-password'" placeholder="••••••••••••"/>
            <button type="button" class="icon-btn" @click="visible=!visible" :aria-label="visible ? t('Скрыть пароль','Hide password') : t('Показать пароль','Show password')">
              <EyeOff v-if="visible" :size="18"/><Eye v-else :size="18"/>
            </button>
          </div>
          <small v-if="register">{{ t('Не менее 12 символов','At least 12 characters') }}</small>
          <div v-if="register && password" class="strength" :class="'quality-'+quality">
            <i v-for="i in 3" :key="i" :class="{filled:i<=quality}"/>
            <small aria-live="polite">{{ quality===1 ? t('Слабый','Weak') : quality===2 ? t('Средний','Fair') : t('Надёжный','Strong') }}</small>
          </div>
        </div>
      </template>
      <label v-if="twoFactor" class="field">{{ t('Одноразовый код', 'One-time code') }}
        <input v-model.trim="code" class="otp" required autocomplete="one-time-code" pattern="([0-9]{6}|[0-9A-Fa-f]{5}(-[0-9A-Fa-f]{5}){3})" maxlength="24" placeholder="000000"/>
      </label>
      <label v-if="confirm && !resend" class="field">{{ t('Код подтверждения','Confirmation code') }}
        <textarea v-model.trim="token" rows="4" required maxlength="1024" spellcheck="false" autocomplete="one-time-code"/>
      </label>
      <div v-if="register" class="consent">
        <input id="terms" type="checkbox" v-model="acceptedTerms" required :aria-label="t('Принимаю учебные условия AEON', 'I accept the AEON practice terms')"/>
        <span><label for="terms">{{ t('Принимаю ', 'I accept the ') }}</label>
          <button type="button" @click="terms?.showModal()">{{ t('условия учебной платформы AEON','AEON practice terms') }}</button>
        </span>
      </div>
      <button class="btn btn-primary" :disabled="loading || (register && !acceptedTerms)">
        <LoaderCircle v-if="loading && !usingPasskey" class="spin" :size="18"/>
        {{ loading && !usingPasskey ? t('Подождите…','Please wait…') : resend ? t('Отправить ещё раз', 'Send again') : confirm ? t('Подтвердить', 'Confirm') : register ? t('Создать аккаунт', 'Create account') : t('Войти', 'Sign in') }}
        <template v-if="!loading"><ShieldCheck v-if="twoFactor" :size="17"/><ArrowRight v-else :size="18"/></template>
      </button>
      <button v-if="confirm" type="button" class="text-btn" @click="resend=!resend;error=''">{{ resend ? t('Ввести код','Enter code') : t('Не пришло письмо?', 'Didn’t get an email?') }}</button>
      <button v-if="twoFactor" type="button" class="text-btn" @click="twoFactor=false;code='';error=''">{{ t('Назад', 'Back') }}</button>
      <RouterLink v-if="confirm" to="/login" class="text-btn">{{ t('Вернуться ко входу', 'Back to sign in') }}</RouterLink>
    </form>
    <div v-if="!register && !confirm && !twoFactor && passkeysSupported" class="passkey-access">
      <div class="auth-divider"><span>{{t('или','or')}}</span></div>
      <button class="btn passkey-button" :disabled="loading" @click="passkeyLogin">
        <LoaderCircle v-if="usingPasskey" class="spin" :size="19"/><Fingerprint v-else :size="19"/>
        {{usingPasskey?t('Подтвердите на устройстве…','Confirm on your device…'):t('Войти с passkey','Sign in with passkey')}}
      </button>
      <small>{{t('Windows Hello, Touch ID или ключ безопасности','Windows Hello, Touch ID or a security key')}}</small>
    </div>
    <RouterLink v-if="!register && !confirm && !twoFactor" to="/confirm" class="text-btn confirm-link"><MailCheck :size="16"/>{{ t('Подтвердить почту', 'Confirm email') }}</RouterLink>
    <dialog ref="terms" class="panel">
      <div class="stack">
        <span class="eyebrow">AEON · {{ t('Версия','Version') }} 1.0</span>
        <h2>{{ t('Условия учебной платформы', 'Practice platform terms') }}</h2>
        <p>{{ t('Для сделок и учебного вывода используйте только условные реквизиты и тестовые единицы. Не переводите реальные деньги.', 'Only use fictional payment details and practice units for deals and simulated withdrawals. Do not send real money.') }}</p>
        <p>{{ t('Подписанные в расширении операции публичны в выбранной тестовой сети. Не вводите в AEON seed-фразу и приватные ключи.', 'Transactions signed in your extension are public on the selected test network. Never enter private keys or a seed phrase into AEON.') }}</p>
        <p>{{ t('Платформа хранит данные профиля, переписку и историю операций. Для проверки профиля используйте вымышленное имя. Арбитр может просматривать спорные сделки и вложения.', 'AEON stores your profile, messages and activity. Use a fictional name for practice verification. Arbitrators can review disputed deals and attachments.') }}</p>
        <button type="button" class="btn btn-primary" @click="terms?.close()">{{ t('Закрыть','Close') }}</button>
      </div>
    </dialog>
    <div v-if="options.demo && !register && !confirm && !twoFactor" class="demo">
      <div class="eyebrow">{{ t('Учебный вход','Demo access') }}</div>
      <div class="row"><button v-for="name in accounts" :key="name" class="btn" :disabled="loading" @click="submit(name.toLowerCase())">{{ name }}</button></div>
    </div>
  </div>
</template>

<style scoped>
.auth-box {width:100%; max-width:404px; margin:auto}
h1 {font-size:clamp(32px,3vw,40px); margin:22px 0 7px}
a:not(.text-btn) {color:var(--text); text-decoration:underline; text-underline-offset:3px}
form.stack {margin-top:30px; gap:20px}
.passkey-access {display:grid; gap:12px; margin-top:20px; text-align:center}
.auth-divider {display:flex; align-items:center; gap:14px; color:var(--muted); font-size:12px}
.auth-divider::before,.auth-divider::after {content:''; flex:1; height:1px; background:var(--line)}
.passkey-button {width:100%; min-height:48px}
.passkey-access small {line-height:1.5; text-wrap:balance}
.confirm-link {display:flex; width:fit-content; margin:24px auto 0; min-height:32px}
.auth-box {padding-block:12px}
.field input {height:48px}
.btn-primary {height:48px; margin-top:4px}
.password-caption {display:flex; align-items:center; justify-content:space-between}
.password-caption a {font-size:13px; font-weight:400}
.password-wrap {position:relative}
.password-wrap input {padding-right:44px}
.password-wrap button {position:absolute; right:6px; top:6px}
.otp {font:500 22px var(--mono); letter-spacing:.3em}
.local-mail {display:block; margin-top:12px; overflow-wrap:anywhere}
code {font:13px var(--mono); color:var(--text)}
.demo {margin-top:28px; display:grid; gap:16px}
.demo .eyebrow {display:flex; align-items:center; gap:14px}
.demo .eyebrow::before,.demo .eyebrow::after {content:""; background:var(--line); height:1px; flex:1}
.demo button {flex:1}
.text-btn {align-self:center; font-size:13px}
.consent,.strength {display:flex; align-items:center; gap:8px; font-size:13px; color:var(--muted)}
.consent input {width:17px; height:17px; margin:0; flex:none}
.consent button {text-align:left; color:var(--text); text-decoration:underline; text-underline-offset:3px}
.strength i {flex:1; height:4px; background:var(--line); border-radius:9px}
.strength i.filled {background:var(--danger)}
.quality-2 i.filled {background:var(--warning)}
.quality-3 i.filled {background:var(--green)}
@media(max-width:480px){
  h1 {margin-top:18px}
  form.stack {margin-top:24px; gap:18px}
  .password-caption {gap:12px; flex-wrap:wrap}
}
</style>
