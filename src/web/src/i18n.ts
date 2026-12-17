import { watch } from 'vue'
import { createI18n } from 'vue-i18n'
import ru from './locales/ru.json'
import en from './locales/en.json'

export type Locale = 'ru' | 'en'
export type MessageKey = keyof typeof ru
const savedLocale: Locale = localStorage.getItem('aeon.lang') === 'en' ? 'en' : 'ru'

export const i18n = createI18n({
  legacy: false,
  globalInjection: false,
  locale: savedLocale,
  fallbackLocale: 'ru',
  messages: { ru, en },
})

// The same Composer is used by Vue components, router guards and API helpers.
export const lang = i18n.global.locale
export function t(key: MessageKey, values: Record<string, unknown> = {}) {
  return i18n.global.t(key, values)
}

watch(lang, value => {
  localStorage.setItem('aeon.lang', value)
  document.documentElement.lang = value
}, { immediate: true })
