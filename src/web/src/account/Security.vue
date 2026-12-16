<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute,useRouter } from 'vue-router'
import { KeyRound, Monitor, ShieldCheck } from 'lucide-vue-next'
import QRCode from 'qrcode'
import { api, post, me, t, notify, lang, forgetSession } from '../api'
import { recoveryCodes } from './recovery'
import Passkeys from './Passkeys.vue'

interface Session { sessionId:string; current:boolean; createdAt:string; ipAddress:string }
const router=useRouter()
const props = defineProps<{inlineRecovery?:boolean;initialEmail?:string}>()
const emit = defineEmits<{close:[]}>()
const recovery = useRoute().path==='/recovery' || props.inlineRecovery
const sessions=ref<Session[]>([])
const password=ref(''), replacement=ref(''), email=ref(props.initialEmail ?? ''), code=ref(''), token=ref('')
const qr=ref(''), secret=ref(''), sent=ref(false), busy=ref(false), localMail=ref(false)
const mode=ref('password')
async function load(){
  if(!recovery) sessions.value=await api('/security/sessions')
  else localMail.value=(await api<{localMail:boolean}>('/auth/options')).localMail
}
function reset(next:string){
  mode.value=next
  password.value=replacement.value=token.value=code.value=qr.value=secret.value=''
}
async function run(action:()=>Promise<void>){
  busy.value=true
  try { await action() }
  catch(e) { notify((e as Error).message,true) }
  finally { busy.value=false }
}
async function remove(id:string){
  await api('/security/sessions/'+id,{method:'DELETE'})
  await load()
}
async function submit(){
  if(recovery && !sent.value) {
    await post('/security/recover',{email:email.value})
    sent.value=true
    return
  }
  if(recovery){
    await post('/security/reset',{token:token.value,password:replacement.value,code:code.value||null})
  } else if(mode.value==='setup'){
    const data=await post<{secret:string;token:string;uri:string}>('/security/setup',{password:password.value})
    qr.value=await QRCode.toDataURL(data.uri,{width:200,margin:2})
    token.value=data.token
    secret.value=data.secret
    mode.value='enable'
    return
  } else {
    const result = await post<{recoveryCodes?:string[]}>('/security/'+mode.value,{password:password.value,token:token.value||null,code:code.value||null,newPassword:replacement.value||null})
    forgetSession()
    if(result?.recoveryCodes) {
      recoveryCodes.value = result.recoveryCodes
      await router.replace('/recovery-codes')
      return
    }
  }
  notify(t('Сохранено. Войдите снова.','Saved. Sign in again.'))
  if (props.inlineRecovery) emit('close')
  await router.replace('/login')
}
onMounted(()=>run(load))
</script>
<template>
  <section class="account ac-recovery" v-if="recovery">
    <button v-if="props.inlineRecovery" type="button" class="text-btn" @click="emit('close')">← {{ t('Ко входу','Back to sign in') }}</button>
    <RouterLink v-else to="/login">← {{ t('Ко входу','Back to sign in') }}</RouterLink>
    <h1 class="page-title">{{ t('Восстановить доступ','Recover access') }}</h1>
    <form class="ac-flow" @submit.prevent="run(submit)">
      <label v-if="!sent" class="field">Email<input type="email" v-model.trim="email" required autocomplete="email"/></label>
      <template v-else>
        <p>{{t('Если аккаунт активен, код придёт на почту. Он действует 30 минут.','If the account is active, a code will arrive by email. It expires in 30 minutes.')}}</p>
        <small v-if="localMail">%LOCALAPPDATA%\AEON\maildrop</small>
        <label class="field">{{t('Код из письма','Email code')}}<textarea required v-model.trim="token" rows="3" maxlength="1024"/></label>
        <label class="field">{{t('Новый пароль · от 12 символов','New password · 12+ characters')}}<input type="password" required minlength="12" maxlength="128" v-model="replacement" autocomplete="new-password"/></label>
        <label class="field">{{t('Код 2FA или резервный код','2FA or recovery code')}}<input pattern="([0-9]{6}|[0-9A-Fa-f]{5}(-[0-9A-Fa-f]{5}){3})" maxlength="24" v-model="code" autocomplete="one-time-code"/></label>
      </template>
      <button class="btn btn-primary" :disabled="busy">{{sent?t('Сменить пароль','Reset password'):t('Получить код','Send code')}}</button>
      <button class="btn" type="button" @click="sent=!sent">{{sent?t('Изменить почту','Edit email'):t('Уже есть код','I have a code')}}</button>
    </form>
  </section>
  <section v-else-if="me" class="account">
    <h1 class="page-title">{{t('Безопасность','Security')}}</h1>
    <div class="ac-grid">
      <Passkeys v-if="!me.isDemo"/>
      <section class="panel ac-flow">
        <h2><ShieldCheck :size="21"/> {{t('Защита входа','Sign-in protection')}}</h2>
        <div class="ac-line"><KeyRound :size="18"/><span class="ac-grow">2FA · TOTP</span><b>{{me.twoFactorEnabled?t('Включена','Enabled'):t('Отключена','Disabled')}}</b></div>
        <p v-if="me.isDemo">{{t('Чтобы задать пароль и включить 2FA, зарегистрируйте личный аккаунт.','Register a personal account to manage your password and 2FA.')}}</p>
        <template v-else>
          <div class="ac-tabs">
            <button :class="{active:mode==='password'}" @click="reset('password')">{{t('Пароль','Password')}}</button>
            <button :class="{active:mode!=='password'}" @click="reset(me.twoFactorEnabled?'disable':'setup')">{{me.twoFactorEnabled?t('Отключить 2FA','Disable 2FA'):t('Подключить 2FA','Set up 2FA')}}</button>
            <button v-if="me.twoFactorEnabled" @click="reset('backup')">{{t('Резервные коды','Recovery codes')}}</button>
          </div>
          <form class="ac-flow" @submit.prevent="run(submit)">
            <label class="field">{{t('Текущий пароль','Current password')}}<input type="password" autocomplete="current-password" v-model="password" required maxlength="128"/></label>
            <label class="field" v-if="mode==='password'">{{t('Новый пароль · от 12 символов','New password · 12+ characters')}}<input type="password" minlength="12" maxlength="128" autocomplete="new-password" v-model="replacement" required/></label>
            <template v-if="qr">
              <p>{{t('Отсканируйте QR-код в приложении-аутентификаторе или введите ключ вручную.','Scan in your authenticator app or enter the key manually.')}}</p>
              <img :src="qr" alt="TOTP QR" width="200"/><code>{{secret}}</code>
            </template>
            <label v-if="me.twoFactorEnabled || mode==='enable'" class="field">{{t('Код из приложения или резервный код','Authenticator or recovery code')}}<input required autocomplete="one-time-code" v-model.trim="code" pattern="([0-9]{6}|[0-9A-Fa-f]{5}(-[0-9A-Fa-f]{5}){3})" maxlength="24"/></label>
            <small>{{t('После изменения защиты все сеансы завершатся. Для входа используйте следующий код.','Changes will sign out all devices. Use the next code to sign in.')}}</small>
            <button class="btn btn-primary" :disabled="busy">{{mode==='setup'?t('Получить QR-код','Get QR code'):t('Подтвердить','Confirm')}}</button>
          </form>
        </template>
      </section>
      <section class="panel">
        <h2>{{t('Активные сеансы','Active sessions')}}</h2>
        <div class="ac-line" v-for="s in sessions" :key="s.sessionId">
          <Monitor :size="20"/><div class="ac-grow"><b>{{s.ipAddress}}</b><p>{{new Date(s.createdAt).toLocaleString(lang)}}</p></div>
          <small v-if="s.current" class="ac-good">{{t('Текущий','Current')}}</small>
          <button v-else class="btn" :disabled="busy" @click="run(()=>remove(s.sessionId))">{{t('Завершить','Revoke')}}</button>
        </div>
      </section>
    </div>
  </section>
</template>
