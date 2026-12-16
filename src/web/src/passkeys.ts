import {post, type TokenPair} from './api'
export const passkeysSupported = !!window.PublicKeyCredential && window.isSecureContext
function decode(value:string):ArrayBuffer {
  const raw=atob(value.replace(/-/g,'+').replace(/_/g,'/'))
  return Uint8Array.from(raw,c=>c.charCodeAt(0)).buffer
}
function encode(value:ArrayBuffer):string {
  return btoa(String.fromCharCode(...new Uint8Array(value))).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'')
}
function serialize(key:PublicKeyCredential) {
  const response=key.response
  const common={id:key.id,rawId:encode(key.rawId),type:key.type,clientExtensionResults:key.getClientExtensionResults()}
  if(response instanceof AuthenticatorAttestationResponse)return {...common,response:{clientDataJSON:encode(response.clientDataJSON),attestationObject:encode(response.attestationObject),transports:response.getTransports()}}
  const assertion=response as AuthenticatorAssertionResponse
  return {...common,response:{clientDataJSON:encode(assertion.clientDataJSON),authenticatorData:encode(assertion.authenticatorData),signature:encode(assertion.signature),userHandle:assertion.userHandle?encode(assertion.userHandle):null}}
}
export async function registerPasskey(password:string,code:string,label:string) {
  const data=await post<{challengeId:string;options:Omit<PublicKeyCredentialCreationOptions,'challenge'|'user'|'excludeCredentials'> & {challenge:string;user:{id:string;name:string;displayName:string};excludeCredentials:{id:string;type:PublicKeyCredentialType}[]}}>('/passkeys/register/options',{password,code:code||null,label})
  const raw=data.options
  const publicKey={...raw,challenge:decode(raw.challenge),user:{...raw.user,id:decode(raw.user.id)},excludeCredentials:raw.excludeCredentials?.map(k=>({...k,id:decode(k.id)}))} as PublicKeyCredentialCreationOptions
  const credential=await navigator.credentials.create({publicKey}) as PublicKeyCredential|null
  if(!credential)throw new Error('Passkey cancelled')
  await post('/passkeys/register/finish',{challengeId:data.challengeId,credential:serialize(credential)})
}
export async function loginPasskey() {
  const data=await post<{challengeId:string;options:{challenge:string;timeout:number;rpId:string;userVerification:UserVerificationRequirement}}>('/passkeys/login/options',{})
  const credential=await navigator.credentials.get({publicKey:{...data.options,challenge:decode(data.options.challenge)}}) as PublicKeyCredential|null
  if(!credential)throw new Error('Passkey cancelled')
  return post<TokenPair>('/passkeys/login/finish',{challengeId:data.challengeId,credential:serialize(credential)})
}
