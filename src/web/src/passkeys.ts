import { startAuthentication, startRegistration, browserSupportsWebAuthn } from '@simplewebauthn/browser'
import type { PublicKeyCredentialCreationOptionsJSON, PublicKeyCredentialRequestOptionsJSON } from '@simplewebauthn/browser'
import { post, type TokenPair } from './api'

export const passkeysSupported = window.isSecureContext && browserSupportsWebAuthn()

export async function registerPasskey(password: string, code: string, label: string) {
  const { challengeId, options } = await post<{ challengeId: string; options: PublicKeyCredentialCreationOptionsJSON }>(
    '/passkeys/register/options', { password, code: code || null, label },
  )
  const credential = await startRegistration({ optionsJSON: options })
  await post('/passkeys/register/finish', { challengeId, credential })
}

export async function loginPasskey() {
  const { challengeId, options } = await post<{ challengeId: string; options: PublicKeyCredentialRequestOptionsJSON }>(
    '/passkeys/login/options', {},
  )
  const credential = await startAuthentication({ optionsJSON: options })
  return post<TokenPair>('/passkeys/login/finish', { challengeId, credential })
}
