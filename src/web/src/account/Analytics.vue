<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { ArrowDownLeft, ArrowUpRight, Search, ShieldCheck } from 'lucide-vue-next'
import { api, notify } from '../api'
import { t, lang } from '../i18n'
import MarketOverview from './marketOverview.vue'
import TimeSeriesChart from '../components/TimeSeriesChart.vue'

interface Point { date:string;available:number;inflow:number;outflow:number }
interface Analytics {
  available:number; locked:number; chain:number|null; points:Point[]; completed:number; volume:number
  market:{low:number; high:number; average:number; count:number}|null
}
interface Risk { address:string; score:number; own:boolean; known:boolean; flag?:string }
const data=ref<Analytics>(), days=ref(30), loading=ref(false)
const address=ref(''), risk=ref<Risk>(), checking=ref(false)
const points=computed(()=>data.value?.points||[])
const shown=(v:number)=>v.toLocaleString(lang.value,{maximumFractionDigits:8})
const label=(v:string)=>new Date(v+'T00:00:00').toLocaleDateString(lang.value,{month:'short',day:'numeric'})
const total=(key:'inflow'|'outflow')=>shown(points.value.reduce((sum,p)=>sum+p[key],0))

watch(days,async value=>{

  loading.value=true
  try {data.value=await api('/analytics?days='+value)}
  catch(e){ notify((e as Error).message,true) }
  finally {loading.value=false}
},{immediate:true})
async function check(){
  checking.value=true
  risk.value=undefined
  try {risk.value=await api('/analytics/risk?address='+encodeURIComponent(address.value))}
  catch(e){notify((e as Error).message,true)}
  finally{checking.value=false}
}
</script>
<template>
  <section class="account">
    <div class="page-head"><h1 class="page-title">{{t('analytics')}}</h1>
      <div class="ac-tabs"><button v-for="n in [7,30,90,365]" :key="n" :class="{active:days===n}" :disabled="loading" @click="days=n">{{n}} {{t('d')}}</button></div>
    </div>
    <MarketOverview/>
    <template v-if="data">
      <div class="ac-stats">
        <div v-for="item in [[t('available'),shown(data.available)],[t('reserved'),shown(data.locked)],['Ethereum Sepolia',data.chain===null?'—':shown(data.chain)],[t('p2pVolume'),shown(data.volume)]]" :key="item[0]" class="panel">
          <small>{{item[0]}}</small><strong>{{item[1]}} <small>ETH</small></strong>
        </div>
      </div>
      <section class="panel ac-flow">
        <div class="ac-split"><h2>{{t('availableBalance')}}</h2><small>{{t('practiceAccountDailyUtc')}}</small></div>
        <TimeSeriesChart v-if="points.length" :points="points.map(point => ({label:label(point.date),value:point.available}))" :label="t('balanceHistory')" />
        <div class="ac-split"><span class="row"><ArrowDownLeft class="ac-good" :size="18"/>{{t('credits')}} · {{total('inflow')}} ETH</span>
          <span class="row"><ArrowUpRight :size="18"/>{{t('debits')}} · {{total('outflow')}} ETH</span></div>
      </section>
      <div class="ac-grid">
        <section class="panel ac-flow">
          <h2>{{t('p2pMarket')}}</h2>
          <div class="ac-split"><span>{{t('yourCompletedDeals')}}</span><b>{{data.completed}}</b></div>
          <template v-if="data.market">
            <p>{{t('ethPriceFromRecentTradesInThisPeriod')}} · {{data.market.count}}</p>
            <strong>{{shown(data.market.average)}} ₽</strong>
            <small>{{t('range')}} · {{shown(data.market.low)}} — {{shown(data.market.high)}} ₽</small>
          </template>
          <p v-else>{{t('thePriceRangeAndAverageWillAppearAfterThe')}}</p>
          <RouterLink class="btn" to="/p2p">{{t('exploreMarket')}}</RouterLink>
        </section>
        <form class="panel ac-flow" @submit.prevent="check">
          <h2><ShieldCheck :size="20"/>{{t('addressCheck')}}</h2>
          <p>{{t('theScoreOnlyConsidersYourTransfersLinkedAddressesAnd')}}</p>
          <input required placeholder="0x…" aria-label="Ethereum" v-model.trim="address" maxlength="42" pattern="0x[0-9a-fA-F]{40}" @input="risk=undefined"/>
          <button class="btn" :disabled="checking"><Search :size="16"/>{{t('check')}}</button>
          <template v-if="risk">
            <b>{{t('risk')}} · {{risk.score}} / 100</b>
            <meter min="0" max="100" low="30" high="70" optimum="0" :value="risk.score"/>
            <p>{{risk.flag || (risk.own?t('yourVerifiedAddress'):risk.known?t('previousRecipient'):t('newAddressConfirmItWithTheRecipient'))}}</p>
          </template>
        </form>
      </div>
    </template>
    <p v-else-if="loading">{{t('loading')}}</p>
  </section>
</template>
