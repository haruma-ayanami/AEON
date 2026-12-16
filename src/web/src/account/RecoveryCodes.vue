<script setup lang="ts">
import { onUnmounted,ref } from 'vue'
import { ShieldCheck, Download } from 'lucide-vue-next'
import { recoveryCodes } from './recovery'
import { t } from '../api'
const saved=ref(false)
function download(){
  const blob=new Blob(['AEON · '+t('одноразовые резервные коды','single-use recovery codes')+'\n\n'+recoveryCodes.value.join('\n')+'\n'],{type:'text/plain;charset=utf-8'})
  const url=URL.createObjectURL(blob)
  const link=document.createElement('a')
  link.href=url
  link.download='aeon-recovery-codes.txt'
  link.click()
  window.setTimeout(()=>URL.revokeObjectURL(url),1000)
}
onUnmounted(()=>{recoveryCodes.value=[]})
</script>
<template>
  <section class="recovery-codes">
    <ShieldCheck :size="30"/>
    <h1>{{t('Сохраните резервные коды','Save your recovery codes')}}</h1>
    <template v-if="recoveryCodes.length">
      <p>{{t('Каждый код можно использовать один раз для входа или восстановления доступа. Сохраните их в надёжном месте отдельно от устройства с аутентификатором. После закрытия этой страницы коды исчезнут.','Each code can be used once to sign in or recover access. Store them securely, separately from your authenticator device. Codes disappear when you leave this page.')}}</p>
      <div class="codes"><code v-for="code in recoveryCodes" :key="code">{{code}}</code></div>
      <button class="btn" @click="download"><Download :size="16"/>{{t('Скачать коды','Download codes')}}</button>
      <label class="row"><input type="checkbox" v-model="saved"/>{{t('Я сохранил коды','I saved these codes')}}</label>
      <RouterLink v-if="saved" class="btn btn-primary" to="/login">{{t('Перейти ко входу','Continue to sign in')}}</RouterLink>
      <button v-else class="btn btn-primary" disabled>{{t('Перейти ко входу','Continue to sign in')}}</button>
    </template>
    <template v-else><p>{{t('Коды здесь больше не хранятся. Войдите с приложением-аутентификатором и создайте новый набор в разделе безопасности.','No recovery codes are stored here. Sign in with your authenticator and generate a new set in Security.')}}</p><RouterLink class="btn" to="/login">{{t('Войти','Sign in')}}</RouterLink></template>
  </section>
</template>
<style scoped>
.recovery-codes{width:min(100%,440px);display:flex;flex-direction:column;gap:18px;margin:auto}
.recovery-codes h1{font-size:30px}
.recovery-codes p{color:var(--muted)}
.codes{display:grid;gap:10px;padding:18px;background:var(--surface);border:1px solid var(--line);border-radius:16px;text-align:center}
.codes code{font:13px var(--mono);letter-spacing:.03em}
</style>
