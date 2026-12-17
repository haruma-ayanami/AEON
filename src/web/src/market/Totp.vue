<script setup lang="ts">
import { me } from '../api'
import { t } from '../i18n'

const code = defineModel<string>({required:true})
</script>
<template>
  <label v-if="me?.twoFactorEnabled" class="p-field">
    {{ t('newCodeFromYour2faApp') }}
    <input v-model.trim="code" inputmode="numeric" pattern="[0-9]{6}" maxlength="6" required placeholder="000000" autocomplete="one-time-code"/>
    <small>{{ t('ifYouAlreadyUsedACodeWaitForThe') }}</small>
  </label>
</template>
