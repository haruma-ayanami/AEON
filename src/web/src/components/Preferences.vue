<script setup lang="ts">
import { Moon, Sun } from 'lucide-vue-next'
import { t, lang, theme } from '../api'
</script>
<template>
  <div class="prefs">
    <button class="icon-btn" type="button" :aria-label="t('Переключить тему', 'Toggle theme')"
      @click="theme = theme === 'dark' ? 'light' : 'dark'">
      <Sun v-if="theme === 'dark'" :size="18"/><Moon v-else :size="18"/>
    </button>
    <div class="languages" role="group" :aria-label="t('Язык', 'Language')">
      <button v-for="value in (['ru', 'en'] as const)" :key="value" type="button"
        :aria-pressed="lang === value" @click="lang = value">{{ value.toUpperCase() }}</button>
    </div>
  </div>
</template>
<style scoped>
.prefs, .languages {display:flex; align-items:center; gap:8px}
.languages {gap:2px; border-radius:100px; padding:3px; border:1px solid var(--line); background:var(--surface)}
.languages button {font:550 11px var(--mono); width:34px; height:26px; border-radius:100px; color:var(--muted)}
.languages button[aria-pressed=true] {color:var(--bg); background:var(--text)}
</style>
