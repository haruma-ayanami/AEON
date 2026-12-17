<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ArrowLeft, ArrowUpRight, CircleCheck, Copy, Download, LoaderCircle, QrCode } from 'lucide-vue-next'
import QRCode from 'qrcode'
import { api } from '../api'
import { t } from '../i18n'
import { assetBalance, copy, explorerLink, nativeAsset, previewTransfer, sendTransfer, shorten, walletError, type AddressInfo, type AssetInfo, type WalletInfo } from '../ethereum'

const props = defineProps<{ items:(AddressInfo & {wallet:WalletInfo})[]; assets:AssetInfo[]; sending:boolean; selected?:string; selectedAsset?:number }>()
const activeAsset=ref(props.selectedAsset??1)
const asset=computed(()=>props.assets.find(a=>a.assetId===activeAsset.value)??props.assets[0]??nativeAsset)
const active = ref(props.selected ?? '')
const choice = computed(() => props.items.find(i => i.addressId === active.value) ?? props.items[0])
const qr = ref('')
const error = ref('')
const recipient = ref('')
const amount = ref('')
const busy = ref(false)
const preview = ref<Awaited<ReturnType<typeof previewTransfer>>>()
const sent = ref('')
const flag = ref<string | null>(null)
const balance=computed(()=>choice.value?assetBalance(choice.value,asset.value.assetId,props.assets.find(a=>a.assetType==='NATIVE')?.assetId,asset.value.nativeSymbol):undefined)
const receiveUri=computed(()=>!choice.value?'':asset.value.contractAddress
  ? 'ethereum:'+asset.value.contractAddress+'@'+asset.value.chainId+'/transfer?address='+choice.value.address
  : 'ethereum:'+choice.value.address+'@'+asset.value.chainId)
watch([() => choice.value?.address,receiveUri], async ([address], _, cleanup) => {
  let cancelled = false
  cleanup(() => { cancelled = true })
  qr.value = ''
  if (!address || props.sending) return
  const image = await QRCode.toDataURL(receiveUri.value, { width: 400, margin: 3, errorCorrectionLevel:'M' })
  if (!cancelled) qr.value = image
}, { immediate:true })

async function submit() {
  if (busy.value) return
  busy.value = true
  error.value = ''
  try {
    if (preview.value) sent.value = await sendTransfer(preview.value.tx)
    else {
      const prepared = await previewTransfer(choice.value.address, recipient.value, amount.value,asset.value)
      const risk = await api<{flag:string|null}>('/analytics/risk?address='+encodeURIComponent(prepared.recipient))
      flag.value = risk.flag
      preview.value = prepared
    }
  } catch (e) {
    error.value = walletError(e)
    preview.value = undefined
  } finally { busy.value = false }
}
</script>
<template>
  <div class="panel transfer stack">
    <RouterLink class="text-btn" to="/wallet"><ArrowLeft :size="17"/>{{ t('wallet') }}</RouterLink>
    <div class="page-head">
      <h1>{{ sending ? t('send') : t('receive') }} {{asset.symbol}}</h1>
      <span class="test-label">{{asset.networkName}}</span>
    </div>
    <div v-if="!items.length" class="stack">
      <p class="muted">{{ t('linkAnEthereumAddressToYourWalletFirst') }}</p>
      <RouterLink to="/wallet" class="btn btn-primary">{{ t('openWallet') }}</RouterLink>
    </div>
    <div v-else-if="sent" class="stack">
      <h3 class="row"><CircleCheck/>{{ t('submittedToTheNetwork') }}</h3>
      <p class="muted">{{ t('thisTransferWillAppearInHistoryOnceFinalized') }}</p>
      <a v-if="explorerLink(asset,sent)" class="btn" :href="explorerLink(asset,sent)" target="_blank" rel="noopener noreferrer">{{t('explorer')}} <ArrowUpRight :size="18"/></a>
      <RouterLink class="btn btn-primary" to="/history">{{ t('activity') }}</RouterLink>
    </div>
    <template v-else>
      <label v-if="!preview" class="field">{{t('asset')}}
        <select v-model="activeAsset" :disabled="busy" @change="amount='';error=''">
          <option v-for="a in assets" :key="a.assetId" :value="a.assetId">{{a.symbol}} · {{a.name}}</option>
        </select>
      </label>
      <div v-if="asset.contractAddress" class="field">{{t('tokenContract')}}<code>{{asset.contractAddress}}</code></div>
      <label v-if="!preview" class="field">{{ sending ? t('from3') : t('receivingAddress') }}
        <select :value="choice.addressId" :disabled="busy" @change="active=($event.target as HTMLSelectElement).value">
          <option v-for="item in items" :key="item.addressId" :value="item.addressId">{{ item.wallet.label }} · {{ shorten(item.address) }}</option>
        </select>
      </label>
      <div v-if="!sending" class="receive stack">
        <img v-if="qr" :src="qr" width="216" height="216" :alt="t('addressQrCode')"/>
        <QrCode v-else :size="64"/>
        <code>{{ choice.address }}</code>
        <p class="muted">{{asset.networkName}}. {{ t('onlyReceiveTheSelectedAssetConfirmTheNetworkAnd') }}</p>
        <button class="btn btn-primary" @click="copy(choice.address)"><Copy :size="17"/>{{ t('copyAddress') }}</button>
        <a v-if="qr" class="text-btn" :href="qr" :download="asset.network+'-'+choice.address+'.png'"><Download :size="16"/>{{ t('downloadQrCode') }}</a>
      </div>
      <form v-else class="stack" @submit.prevent="submit">
        <div v-if="error" class="alert" role="alert">{{ error }}</div>
        <template v-if="preview">
          <div class="alert" v-if="flag" role="alert">{{ t('aeonRiskLabel') }}: {{ flag }}</div>
          <div class="field">{{ t('from3') }}<code>{{ preview.tx.from }}</code></div>
          <div class="field">{{ t('to3') }}<code>{{ preview.recipient }}</code></div>
          <div class="page-head"><span>{{ t('amount') }}</span><strong>{{ preview.amount }} {{preview.symbol}}</strong></div>
          <div class="page-head"><span>{{ t('estimatedFee') }}</span><strong>≈ {{ preview.fee }} {{preview.feeSymbol}}</strong></div>
          <p class="muted">{{ t('checkTheNetworkAddressAndFinalFeeInYour') }}</p>
          <button type="button" class="text-btn" :disabled="busy" @click="preview=undefined">{{ t('edit') }}</button>
        </template>
        <template v-else>
          <label class="field">{{ t('recipientAddress') }}
            <input v-model.trim="recipient" required spellcheck="false" :disabled="busy" autocomplete="off" placeholder="0x…" maxlength="42"/>
          </label>
          <label class="field">{{ t('amount') }} · {{asset.symbol}}
            <input v-model.trim="amount" required inputmode="decimal" :disabled="busy" placeholder="0.00"/>
            <small v-if="balance?.amount!==null && balance?.amount!==undefined">{{ t('lastBalance') }} · {{ balance.amount }} {{asset.symbol}}</small>
          </label>
        </template>
        <button class="btn btn-primary" :disabled="busy"><LoaderCircle v-if="busy" class="spin" :size="17"/>{{ preview ? t('signInWallet') : t('reviewTransfer') }}</button>
      </form>
    </template>
  </div>
</template>
<style scoped>
.transfer {max-width:584px; margin:auto; gap:24px}
.transfer>.text-btn {align-self:flex-start}
.stack {gap:20px}
code {font:14px/1.6 var(--mono); overflow-wrap:anywhere; color:var(--text); user-select:all}
.receive {text-align:center; align-items:center}
.receive img {border-radius:16px; max-width:100%; height:auto}
.receive .btn {width:100%}
</style>
