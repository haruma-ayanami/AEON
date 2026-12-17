import assert from 'node:assert/strict'
import { fileURLToPath } from 'node:url'
import { createServer } from 'vite'

const server = await createServer({
  root: fileURLToPath(new URL('../', import.meta.url)), configFile: false,
  optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false }, appType: 'custom',
})
try {
  const { tokenPairSchema, evidenceFileSchema } = await server.ssrLoadModule('/src/validation.ts')
  const valid = { accessToken: 'test-token', refreshToken: 'test-refresh',
    expiresAt: '2026-12-17T10:00:00.1234567Z', refreshExpiresAt: '2026-12-31T10:00:00+07:00' }
  assert.ok(tokenPairSchema.safeParse(valid).success)
  for (const data of [null, {}, 'invalid', { ...valid, expiresAt: 'tomorrow' },
    { ...valid, accessToken: '' }, { ...valid, refreshToken: 123 }]) {
    assert.equal(tokenPairSchema.safeParse(data).success, false)
  }
  assert.ok(evidenceFileSchema.safeParse({ size: 5 * 1024 * 1024, type: 'application/pdf' }).success)
  for (const data of [{ size: 0, type: 'image/png' }, { size: 5242881, type: 'image/png' },
    { size: 10, type: 'text/html' }, { size: -1, type: 'image/jpeg' }]) {
    assert.equal(evidenceFileSchema.safeParse(data).success, false)
  }
  const { searchPages } = await server.ssrLoadModule('/src/components/pageSearch.ts')
  const pages = [{ name: 'Кошелёк', to: '/wallet' }, { name: 'Безопасность', to: '/security' },
    { name: 'История', to: '/history' }]
  assert.deepEqual(searchPages(pages, '  '), pages)
  assert.equal(searchPages(pages, 'кошелек')[0]?.to, '/wallet')
  assert.equal(searchPages(pages, 'кошелк')[0]?.to, '/wallet')
  assert.equal(searchPages(pages, 'securty')[0]?.to, '/security')
  assert.deepEqual(searchPages(pages, 'zzzzzzzzzzzzzzzz'), [])
  assert.equal(searchPages([{ name: 'Security', to: '/security' }], 'securty')[0]?.to, '/security')
  console.log('PASS: session validation, attachment boundaries, RU/EN typo search and empty results')
} finally { await server.close() }
