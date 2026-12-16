<script setup lang="ts">
import { me, t } from '../api'

const code = defineModel<string>({required:true})
</script>
<template>
  <label v-if="me?.twoFactorEnabled" class="p-field">
    {{ t('Новый код из приложения 2FA','New code from your 2FA app') }}
    <input v-model.trim="code" inputmode="numeric" pattern="[0-9]{6}" maxlength="6" required placeholder="000000" autocomplete="one-time-code"/>
    <small>{{ t('Если вы уже использовали код, дождитесь следующего.', 'If you already used a code, wait for the next one.') }}</small>
  </label>
</template>
