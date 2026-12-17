import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { createI18n } from 'vue-i18n'
import { createServer } from 'vite'
import { nextTick, watchEffect } from 'vue'
import { fileURLToPath } from 'node:url'

const ru = JSON.parse(readFileSync(new URL('../src/locales/ru.json', import.meta.url)))
const en = JSON.parse(readFileSync(new URL('../src/locales/en.json', import.meta.url)))
assert.deepEqual(Object.keys(ru).sort(), Object.keys(en).sort(), 'Locale keys must match')
for (const key of Object.keys(ru)) {
  const placeholders = value => [...value.matchAll(/\{([a-zA-Z]\w*)\}/g)].map(m => m[1]).sort()
  assert.deepEqual(placeholders(ru[key]), placeholders(en[key]), `Interpolation mismatch: ${key}`)
}
const i18n = createI18n({ legacy: false, locale: 'ru', fallbackLocale: 'ru', messages: { ru, en } })
const errors = []
const originalError = console.error
console.error = (...args) => errors.push(args.join(' '))
try {
  for (const locale of ['ru', 'en']) {
    i18n.global.locale.value = locale
    for (const key of Object.keys(ru)) {
      assert.equal(typeof i18n.global.t(key, { decimals: 8, symbol: 'ETH' }), 'string')
    }
  }
} finally { console.error = originalError }
assert.deepEqual(errors, [], 'Every message must compile without errors')
i18n.global.locale.value = 'ru'
assert.equal(i18n.global.t('signIn'), 'Войти')
i18n.global.locale.value = 'en'
assert.equal(i18n.global.t('signIn'), 'Sign in')
assert.equal(i18n.global.t('tooManyDecimalPlacesAllowed', { decimals: 8 }), 'Too many decimal places. Allowed: 8')
// Load the actual application module without opening an HTTP listener.
const storage = new Map([['aeon.lang', 'invalid-locale']])
const previousStorage = Object.getOwnPropertyDescriptor(globalThis, 'localStorage')
const previousDocument = Object.getOwnPropertyDescriptor(globalThis, 'document')
Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
  getItem: key => storage.get(key) ?? null,
  setItem: (key, value) => storage.set(key, value),
} })
Object.defineProperty(globalThis, 'document', { configurable: true, value: { documentElement: { lang: '' } } })
const server = await createServer({
  root: fileURLToPath(new URL('../', import.meta.url)), configFile: false,
  optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false }, appType: 'custom',
})
try {
  const app = await server.ssrLoadModule('/src/i18n.ts')
  assert.equal(app.lang.value, 'ru', 'Invalid stored locale must fall back to Russian')
  let translated = ''
  const stop = watchEffect(() => { translated = app.t('signIn') })
  app.lang.value = 'en'
  await nextTick()
  assert.equal(translated, 'Sign in', 'Existing UI effects must update on locale change')
  assert.equal(storage.get('aeon.lang'), 'en')
  assert.equal(document.documentElement.lang, 'en')
  app.lang.value = 'ru'
  await nextTick()
  assert.equal(translated, 'Войти')
  stop()
} finally {
  await server.close()
  if (previousStorage) Object.defineProperty(globalThis, 'localStorage', previousStorage)
  else delete globalThis.localStorage
  if (previousDocument) Object.defineProperty(globalThis, 'document', previousDocument)
  else delete globalThis.document
}
console.log(`PASS: ${Object.keys(ru).length} RU/EN keys, compilation, interpolation, reactive switching, persistence and document language`)
