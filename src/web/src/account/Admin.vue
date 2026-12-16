<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { useRoute } from 'vue-router'
import { Gavel, RefreshCw, Search, ArrowUpRight } from 'lucide-vue-next'
import { api,post,t,lang,notify,me } from '../api'
import type {AssetInfo} from '../ethereum'

type Row = Record<string,string|number|boolean|null>
const route = useRoute()
const tabs = computed<Record<string,string>>(()=>({
  overview:t('Обзор','Overview'), users:t('Пользователи','Users'), kyc:t('Проверки','Reviews'),
  offers:t('Объявления','Offers'), deals:t('Сделки','Deals'), ledger:t('Проводки','Ledger'),
  risk:t('Метки риска','Risk labels'), audit:t('Аудит','Audit'), system:t('Система','System'), catalog:t('Справочники','Catalog')
}))
const labels = computed<Record<string,string>>(()=>({
  users:t('Пользователи','Users'),active:t('Активные','Active users'),wallets:t('Кошельки','Wallets'),
  offers:t('Объявления','Offers'),deals:t('Сделки','Deals'),disputes:t('Споры','Disputes'),
  locked:t('В резерве · ETH','Reserved · ETH'),pending:t('Ожидают проверки','Pending reviews'),
  lastSync:t('Синхронизация Sepolia','Sepolia sync'), nickname:t('Пользователь','User'), email:'Email',
  status:t('Статус','Status'), role:t('Роль','Role'), kycLevel:'KYC',name:t('Имя','Name'),country:t('Страна','Country'),
  createdAt:t('Время','Time'),side:t('Сторона','Side'), price:t('Цена · ₽','Price · ₽'),availableAmount:t('Доступно · ETH','Available · ETH'),
  seller:t('Продавец','Seller'),buyer:t('Покупатель','Buyer'), dealNumber:'№',amount:'ETH',fiatAmount:'RUB',
  operation:t('Операция','Operation'),account:t('Счёт','Account'),balanceAfter:t('Остаток','Balance'),
  address:t('Адрес','Address'),reason:t('Причина','Reason'),action:t('Событие','Event'),resourceId:'ID',
  blockedReason:t('Причина','Reason'), accounts:t('Счета','Accounts'), mismatches:t('Расхождения','Mismatches'),
  net:t('Сумма проводок','Net postings'), pendingMail:t('Очередь писем','Mail queue'), syncedAt:t('Последний опрос','Last sync'),
  syncedBlock:t('Высота блока','Block height'),addresses:t('Адреса','Addresses'),runtime:'.NET',symbol:t('Актив','Asset'),
  code:t('Сеть','Network'),decimals:t('Точность','Decimals'),isActive:t('Включён','Enabled'),
  assetType:t('Тип актива','Asset type'),contractAddress:t('Контракт','Contract')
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
    notify(t('Токен добавлен','Token added')+' · '+added.symbol+' · '+added.contractAddress)
  }catch(e){notify((e as Error).message,true)}
  finally{pending.value=false}
}
const modal=ref<HTMLDialogElement>(), decision=ref<{url:string;approve:boolean;name:string}>()
const columns=computed(()=>Object.keys(rows.value[0]||{}).filter(key=>labels.value[key]))
function format(key:string,v:Row[string]){
  if(v==null) return '—'
  if(typeof v==='boolean')return v?t('Да','Yes'):t('Нет','No')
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
    notify(t('Сохранено','Saved'))
  } catch(e){notify((e as Error).message,true)}
  finally{pending.value=false}
}
</script>
<template>
  <section class="account ac-admin">
    <div class="page-head"><h1 class="page-title">{{ t('Управление','Administration') }}</h1>
      <button class="btn" :disabled="pending" @click="load"><RefreshCw :size="16"/>{{t('Обновить','Refresh')}}</button>
    </div>
    <div class="ac-tabs"><RouterLink v-for="(label,key) in tabs" :key="key" :class="{active:key===section}" :to="'/admin/'+key">{{ label }}</RouterLink></div>
    <template v-if="['overview','system'].includes(section)">
      <div class="ac-stats">
        <article class="panel" v-for="(value,key) in overview" :key="key"><small>{{labels[key]}}</small><strong :class="{'ac-date':key==='lastSync'}">{{format(key,value)}}</strong></article>
      </div>
      <div class="ac-grid">
        <RouterLink class="panel ac-split" to="/p2p/deposits-admin"><ArrowUpRight/><b class="ac-grow">{{t('Учебные пополнения','Practice deposits')}}</b><ArrowUpRight/></RouterLink>
        <RouterLink class="panel ac-split" to="/p2p/arbitration"><Gavel/><b class="ac-grow">{{t('Разобрать споры','Review disputes')}}</b><ArrowUpRight/></RouterLink>
        <RouterLink class="panel ac-split" to="/p2p/withdrawals-admin"><ArrowUpRight/><b class="ac-grow">{{t('Заявки на вывод','Withdrawal requests')}}</b><ArrowUpRight/></RouterLink>
      </div>
    </template>
    <section v-else class="panel ac-flow">
      <form class="ac-flow" v-if="section==='catalog'" @submit.prevent="addToken">
        <h2>{{t('Добавить ERC-20','Add ERC-20')}}</h2>
        <p>{{t('Укажите контракт в выбранной тестовой сети. Сервер проверит сеть и прочитает название, тикер и точность из контракта.','Enter a contract on the selected test network. The server verifies the network and reads its name, symbol and decimals.')}}</p>
        <label class="field">{{t('Сеть','Network')}}<select v-model="tokenNetwork" :disabled="pending"><option v-for="n in tokenNetworks" :key="n.networkId" :value="n.networkId">{{n.networkName}}</option></select></label>
        <div class="ac-split"><input v-model.trim="tokenContract" required placeholder="0x…" aria-label="ERC-20 contract" maxlength="42" pattern="0x[0-9a-fA-F]{40}"/>
        <button class="btn" :disabled="pending">{{t('Проверить и добавить','Verify and add')}}</button></div>
      </form>
      <form class="ac-split" v-if="section==='users'" @submit.prevent="load">
        <input v-model.trim="query" type="search" :placeholder="t('Имя или email','Nickname or email')"/>
        <button class="btn" :disabled="pending"><Search :size="16"/>{{t('Поиск','Search')}}</button>
      </form>
      <form class="ac-split" v-if="section==='risk'" @submit.prevent="mutate('/admin/risk',{address,reason})">
        <input required v-model.trim="address" placeholder="0x…" pattern="0x[0-9a-fA-F]{40}"/>
        <input required v-model.trim="reason" :placeholder="t('Причина','Reason')" maxlength="300"/>
        <button class="btn" :disabled="pending">{{t('Отметить','Flag')}}</button>
      </form>
      <div v-if="!rows.length" class="ac-empty">{{pending?t('Загрузка…','Loading…'):t('Нет записей','No records')}}</div>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th v-for="k in columns" :key="k">{{labels[k]}}</th><th v-if="['kyc','users','offers','risk','catalog'].includes(section)"></th></tr></thead>
          <tbody><tr v-for="(row,i) in rows" :key="i">
            <td v-for="k in columns" :key="k"><span :class="{badge:k==='status'}">{{format(k,row[k])}}</span></td>
            <td v-if="section==='kyc' && row.userId!==me?.userId"><div class="row"><button class="btn" @click="openDecision(row,true)">{{t('Принять','Approve')}}</button><button class="btn btn-danger" @click="openDecision(row,false)">{{t('Отклонить','Reject')}}</button></div></td>
            <td v-if="(section==='users' && row.role!=='ADMIN' && ['ACTIVE','BLOCKED'].includes(String(row.status))) || (section==='offers' && row.status!=='CLOSED')">
              <button class="btn" @click="openDecision(row,row.status==='BLOCKED')">{{row.status==='BLOCKED'?t('Разблокировать','Unblock'):t('Заблокировать','Block')}}</button>
            </td>
            <td v-if="section==='risk'"><button class="btn" :disabled="pending" @click="mutate('/admin/risk',{address:row.address,reason:null})">{{t('Снять','Remove')}}</button></td>
            <td v-if="section==='catalog'"><button class="btn" :disabled="pending" @click="mutate('/admin/catalog/'+row.assetId,{approve:!row.isActive})">{{row.isActive?t('Скрыть','Hide'):t('Показать','Show')}}</button></td>
          </tr></tbody>
        </table>
      </div>
    </section>
    <dialog ref="modal" class="panel">
      <form class="ac-flow" v-if="decision" @submit.prevent="mutate(decision.url,{approve:decision.approve,reason:reason||null})">
        <h2>{{tabs[section]}} · {{decision.name}}</h2>
        <p>{{decision.approve?t('Подтвердите одобрение или снятие ограничения.','Confirm approval or removal of the restriction.'):t('Укажите причину. Её увидит пользователь.','Provide a reason. The user will see it.')}}</p>
        <textarea v-if="!decision.approve" required maxlength="300" v-model.trim="reason" rows="3"></textarea>
        <div class="row"><button class="btn btn-primary" :disabled="pending">{{t('Подтвердить','Confirm')}}</button><button type="button" class="btn" @click="modal?.close()">{{t('Отмена','Cancel')}}</button></div>
      </form>
    </dialog>
  </section>
</template>
