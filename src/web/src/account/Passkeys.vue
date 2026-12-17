<script setup lang="ts">
import {onMounted,ref} from 'vue'
import { api, post, notify, forgetSession } from '../api'
import { t } from '../i18n'
import {registerPasskey,passkeysSupported} from '../passkeys'
import {useRouter} from 'vue-router'
const router=useRouter()
const keys=ref<{id:string;label:string;createdAt:string;lastUsedAt:string|null}[]>([])
const password=ref(''),code=ref(''),label=ref(''),busy=ref(false)
async function load(){keys.value=await api('/passkeys')}
async function run(id?:string){
  if(busy.value)return
  busy.value=true
  try{
    if(id){
      await post('/passkeys/'+id+'/delete',{password:password.value,code:code.value||null})
      forgetSession();await router.replace('/login');return
    }
    await registerPasskey(password.value,code.value,label.value)
    await load();notify(t('passkeyAdded'))
  }catch(e){notify((e as Error).name==='NotAllowedError'?t('operationCancelled'):(e as Error).message,true)}
  finally{password.value=code.value='';busy.value=false}
}
onMounted(()=>load().catch(e=>notify(e.message,true)))
</script>
<template>
  <section class="panel ac-flow">
    <h2>Passkey</h2>
    <p>{{t('signInWithDeviceVerificationAddingOrRemovingA')}}</p>
    <p v-if="!passkeysSupported">{{t('passkeysRequireASupportedBrowserAndHttpsOrLocalhost')}}</p>
    <form class="ac-flow" @submit.prevent="run()">
      <label class="field">{{t('label')}}<input v-model="label" maxlength="100"/></label>
      <label class="field">{{t('currentPassword')}}<input v-model="password" type="password" autocomplete="current-password" required maxlength="128"/></label>
      <label class="field">{{t('2faCodeWhenEnabled')}}<input v-model="code" autocomplete="one-time-code" maxlength="24"/></label>
      <button class="btn btn-primary" :disabled="busy||!passkeysSupported">{{t('addPasskey')}}</button>
    </form>
    <div v-for="key in keys" :key="key.id" class="ac-line"><span class="ac-grow">{{key.label}}<small>{{new Date(key.createdAt).toLocaleString()}}</small></span><button class="btn" :disabled="busy||!password" @click="run(key.id)">{{t('remove2')}}</button></div>
  </section>
</template>
