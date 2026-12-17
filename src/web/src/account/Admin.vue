<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { useRoute } from 'vue-router'
import { Gavel, RefreshCw, Search, ArrowUpRight } from 'lucide-vue-next'
import { api, post, notify, me } from '../api'
import { t, lang } from '../i18n'
import type {AssetInfo} from '../ethereum'

type Row = Record<string,string|number|boolean|null>
const route = useRoute()
const tabs = computed<Record<string,string>>(()=>({
  overview:t('overview'), users:t('users'), kyc:t('reviews'),
  offers:t('offers'), deals:t('deals'), ledger:t('ledger'),
  risk:t('riskLabels'), audit:t('audit'), system:t('system'), catalog:t('catalog')
}))
const labels = computed<Record<string,string>>(()=>({
  users:t('users'),active:t('activeUsers'),wallets:t('wallets'),
  offers:t('offers'),deals:t('deals'),disputes:t('disputes'),
  locked:t('reservedEth'),pending:t('pendingReviews'),
  lastSync:t('sepoliaSync'), nickname:t('user'), email:'Email',
  status:t('status'), role:t('role'), kycLevel:'KYC',name:t('name'),country:t('country'),
  createdAt:t('time'),side:t('side'), price:t('price'),availableAmount:t('availableEth'),
  seller:t('seller'),buyer:t('buyer'), dealNumber:'№',amount:'ETH',fiatAmount:'RUB',
  operation:t('operation'),account:t('account'),balanceAfter:t('balance'),
  address:t('address'),reason:t('reason'),action:t('event'),resourceId:'ID',
  blockedReason:t('reason'), accounts:t('accounts'), mismatches:t('mismatches'),
  net:t('netPostings'), pendingMail:t('mailQueue'), syncedAt:t('lastSync'),
  syncedBlock:t('blockHeight'),addresses:t('addresses'),runtime:'.NET',symbol:t('asset'),
  code:t('network'),decimals:t('decimals'),isActive:t('enabled'),
  assetType:t('assetType'),contractAddress:t('contract')
}))
const section=computed(()=>route.path.split('/')[2]||'overview')
const overview=ref<Row>({}), rows=ref<Row[]>([])
const query=ref(''),reason=ref(''),address=ref(''),pending=ref(false)
const tokenContract=ref('')
const tokenNetwork=ref(1),networkCatalog=ref<AssetInfo[]>([])
const tokenNetworks=computed(()=>[...new Map(networkCatalog.value.map(a=>[a.networkId,a])).values()])
async function addToken(){
  pending.value=true
  try{
    const added=await post<{symbol:string;name:string;contractAddress:string}>('/admin/tokens',{contractAddress:tokenContract.value,networkId:tokenNetwork.value})
    tokenContract.value=''
    await load()
    notify(t('tokenAdded')+' · '+added.symbol+' · '+added.contractAddress)
  }catch(e){notify((e as Error).message,true)}
  finally{pending.value=false}
}
const modal=ref<HTMLDialogElement>(), decision=ref<{url:string;approve:boolean;name:string}>()
const columns=computed(()=>Object.keys(rows.value[0]||{}).filter(key=>labels.value[key]))
function format(key:string,v:Row[string]){
  if(v==null) return '—'
  if(typeof v==='boolean')return v?t('yes'):t('no')
  if(key==='createdAt'||key==='lastSync'||key==='syncedAt')return new Date(v as string).toLocaleString(lang.value)
  if(typeof v==='number')return v.toLocaleString(lang.value,{maximumFractionDigits:8})
  return v
}
let revision=0
async function load(){
  const rev=++revision
  pending.value=true
  try {
    const path='/admin/'+section.value
    if(section.value==='catalog')networkCatalog.value=await api('/assets')
    if(['overview','system'].includes(section.value))overview.value=await api(path)
    else {
      const result=await api<Row[]>(path+(section.value==='users'?'?q='+encodeURIComponent(query.value):''))
      if(rev===revision) rows.value=result
    }
  } catch(e){ notify((e as Error).message,true) }
  finally { if(rev===revision)pending.value=false }
}
watch(section,()=>{rows.value=[];query.value='';reason.value='';load()},{immediate:true})
function openDecision(row:Row,approve:boolean){
  const id=row.verificationId||row.userId||row.offerId
  decision.value={url:'/admin/'+section.value+'/'+id+(section.value==='users'?'/status':''), approve,name:String(row.nickname)}
  reason.value=''
  modal.value?.showModal()
}
async function mutate(url:string,body:unknown){
  pending.value=true
  try {
    await post(url,body)
    modal.value?.close()
    address.value=reason.value=''
    await load()
    notify(t('saved'))
  } catch(e){notify((e as Error).message,true)}
  finally{pending.value=false}
}
</script>
<template>
  <section class="account ac-admin">
    <div class="page-head"><h1 class="page-title">{{ t('administration') }}</h1>
      <button class="btn" :disabled="pending" @click="load"><RefreshCw :size="16"/>{{t('refresh')}}</button>
    </div>
    <div class="ac-tabs"><RouterLink v-for="(label,key) in tabs" :key="key" :class="{active:key===section}" :to="'/admin/'+key">{{ label }}</RouterLink></div>
    <template v-if="['overview','system'].includes(section)">
      <div class="ac-stats">
        <article class="panel" v-for="(value,key) in overview" :key="key"><small>{{labels[key]}}</small><strong :class="{'ac-date':key==='lastSync'}">{{format(key,value)}}</strong></article>
      </div>
      <div class="ac-grid">
        <RouterLink class="panel ac-split" to="/p2p/deposits-admin"><ArrowUpRight/><b class="ac-grow">{{t('practiceDeposits')}}</b><ArrowUpRight/></RouterLink>
        <RouterLink class="panel ac-split" to="/p2p/arbitration"><Gavel/><b class="ac-grow">{{t('reviewDisputes')}}</b><ArrowUpRight/></RouterLink>
        <RouterLink class="panel ac-split" to="/p2p/withdrawals-admin"><ArrowUpRight/><b class="ac-grow">{{t('withdrawalRequests')}}</b><ArrowUpRight/></RouterLink>
      </div>
    </template>
    <section v-else class="panel ac-flow">
      <form class="ac-flow" v-if="section==='catalog'" @submit.prevent="addToken">
        <h2>{{t('addErc20')}}</h2>
        <p>{{t('enterAContractOnTheSelectedTestNetworkThe')}}</p>
        <label class="field">{{t('network')}}<select v-model="tokenNetwork" :disabled="pending"><option v-for="n in tokenNetworks" :key="n.networkId" :value="n.networkId">{{n.networkName}}</option></select></label>
        <div class="ac-split"><input v-model.trim="tokenContract" required placeholder="0x…" aria-label="ERC-20 contract" maxlength="42" pattern="0x[0-9a-fA-F]{40}"/>
        <button class="btn" :disabled="pending">{{t('verifyAndAdd')}}</button></div>
      </form>
      <form class="ac-split" v-if="section==='users'" @submit.prevent="load">
        <input v-model.trim="query" type="search" :placeholder="t('nicknameOrEmail')"/>
        <button class="btn" :disabled="pending"><Search :size="16"/>{{t('search')}}</button>
      </form>
      <form class="ac-split" v-if="section==='risk'" @submit.prevent="mutate('/admin/risk',{address,reason})">
        <input required v-model.trim="address" placeholder="0x…" pattern="0x[0-9a-fA-F]{40}"/>
        <input required v-model.trim="reason" :placeholder="t('reason')" maxlength="300"/>
        <button class="btn" :disabled="pending">{{t('flag')}}</button>
      </form>
      <div v-if="!rows.length" class="ac-empty">{{pending?t('loading'):t('noRecords')}}</div>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th v-for="k in columns" :key="k">{{labels[k]}}</th><th v-if="['kyc','users','offers','risk','catalog'].includes(section)"></th></tr></thead>
          <tbody><tr v-for="(row,i) in rows" :key="i">
            <td v-for="k in columns" :key="k"><span :class="{badge:k==='status'}">{{format(k,row[k])}}</span></td>
            <td v-if="section==='kyc' && row.userId!==me?.userId"><div class="row"><button class="btn" @click="openDecision(row,true)">{{t('approve')}}</button><button class="btn btn-danger" @click="openDecision(row,false)">{{t('reject')}}</button></div></td>
            <td v-if="(section==='users' && row.role!=='ADMIN' && ['ACTIVE','BLOCKED'].includes(String(row.status))) || (section==='offers' && row.status!=='CLOSED')">
              <button class="btn" @click="openDecision(row,row.status==='BLOCKED')">{{row.status==='BLOCKED'?t('unblock'):t('block')}}</button>
            </td>
            <td v-if="section==='risk'"><button class="btn" :disabled="pending" @click="mutate('/admin/risk',{address:row.address,reason:null})">{{t('remove')}}</button></td>
            <td v-if="section==='catalog'"><button class="btn" :disabled="pending" @click="mutate('/admin/catalog/'+row.assetId,{approve:!row.isActive})">{{row.isActive?t('hide'):t('show')}}</button></td>
          </tr></tbody>
        </table>
      </div>
    </section>
    <dialog ref="modal" class="panel">
      <form class="ac-flow" v-if="decision" @submit.prevent="mutate(decision.url,{approve:decision.approve,reason:reason||null})">
        <h2>{{tabs[section]}} · {{decision.name}}</h2>
        <p>{{decision.approve?t('confirmApprovalOrRemovalOfTheRestriction'):t('provideAReasonTheUserWillSeeIt')}}</p>
        <textarea v-if="!decision.approve" required maxlength="300" v-model.trim="reason" rows="3"></textarea>
        <div class="row"><button class="btn btn-primary" :disabled="pending">{{t('confirm')}}</button><button type="button" class="btn" @click="modal?.close()">{{t('cancel')}}</button></div>
      </form>
    </dialog>
  </section>
</template>
