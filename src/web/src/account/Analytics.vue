<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { ArrowDownLeft, ArrowUpRight, Search, ShieldCheck } from 'lucide-vue-next'
import { api,t,notify,lang } from '../api'
import MarketOverview from './marketOverview.vue'

interface Point { date:string;available:number;inflow:number;outflow:number }
interface Analytics {
  available:number; locked:number; chain:number|null; points:Point[]; completed:number; volume:number
  market:{low:number; high:number; average:number; count:number}|null
}
interface Risk { address:string; score:number; own:boolean; known:boolean; flag?:string }
const data=ref<Analytics>(), days=ref(30), cursor=ref(-1), loading=ref(false)
const address=ref(''), risk=ref<Risk>(), checking=ref(false)
const points=computed(()=>data.value?.points||[])
const max=computed(()=>Math.max(.00000001,...points.value.map(p=>p.available))*1.12)
const selected=computed(()=>points.value.at(cursor.value))
const x=(i:number)=>i*800/(points.value.length-1)
const y=(v:number)=>190-v*180/max.value
const line=computed(()=>points.value.map((p,i)=>(i?'L':'M')+x(i)+' '+y(p.available)).join(' '))
const shown=(v:number)=>v.toLocaleString(lang.value,{maximumFractionDigits:8})
const label=(v:string)=>new Date(v+'T00:00:00').toLocaleDateString(lang.value,{month:'short',day:'numeric'})
const total=(key:'inflow'|'outflow')=>shown(points.value.reduce((sum,p)=>sum+p[key],0))
function track(e:PointerEvent){
  const rect=(e.currentTarget as SVGSVGElement).getBoundingClientRect()
  cursor.value=Math.max(0,Math.min(points.value.length-1,Math.round((e.clientX-rect.left)/rect.width*(points.value.length-1))))
}
watch(days,async value=>{
  cursor.value=-1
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
    <div class="page-head"><h1 class="page-title">{{t('Аналитика','Analytics')}}</h1>
      <div class="ac-tabs"><button v-for="n in [7,30,90,365]" :key="n" :class="{active:days===n}" :disabled="loading" @click="days=n">{{n}} {{t('д','d')}}</button></div>
    </div>
    <MarketOverview/>
    <template v-if="data">
      <div class="ac-stats">
        <div v-for="item in [[t('Доступно','Available'),shown(data.available)],[t('В резерве','Reserved'),shown(data.locked)],['Ethereum Sepolia',data.chain===null?'—':shown(data.chain)],[t('Объём P2P','P2P volume'),shown(data.volume)]]" :key="item[0]" class="panel">
          <small>{{item[0]}}</small><strong>{{item[1]}} <small>ETH</small></strong>
        </div>
      </div>
      <section class="panel ac-flow">
        <div class="ac-split"><h2>{{t('Доступный баланс','Available balance')}}</h2><small>{{t('Учебный счёт · по дням UTC','Practice account · daily UTC')}}</small></div>
        <div v-if="selected" class="ac-split">
          <b>{{label(selected.date)}} · {{shown(selected.available)}} ETH</b>
          <small>+{{shown(selected.inflow)}} / −{{shown(selected.outflow)}} ETH</small>
        </div>
        <svg v-if="points.length" viewBox="0 0 800 200" preserveAspectRatio="none" class="ac-chart" @pointermove="track" @pointerleave="cursor=-1" role="img" :aria-label="t('Изменение баланса','Balance history')">
          <defs><linearGradient id="ac-fill" x1="0%" y1="0%" x2="0%" y2="100%"><stop stop-color="currentColor" stop-opacity=".3"/><stop offset="1" stop-color="currentColor" stop-opacity=".01"/></linearGradient></defs>
          <line v-for="n in 5" :key="n" x1="0" x2="800" :y1="(n-1)*45+10" :y2="(n-1)*45+10" stroke="var(--line)" stroke-dasharray="4 5"/>
          <path :d="line+' L800 195 L0 195 Z'" fill="url(#ac-fill)"/>
          <path :d="line" stroke="currentColor" vector-effect="non-scaling-stroke" stroke-width="2.5" fill="none"/>
          <line v-if="cursor>=0" :x1="x(cursor)" :x2="x(cursor)" y1="0" y2="195" stroke="currentColor"/>
        </svg>
        <div v-if="points.length" class="ac-split"><small v-for="i in [0,Math.floor(points.length/2),points.length-1]" :key="i">{{label(points[i].date)}}</small></div>
        <div class="ac-split"><span class="row"><ArrowDownLeft class="ac-good" :size="18"/>{{t('Зачислено','Credits')}} · {{total('inflow')}} ETH</span>
          <span class="row"><ArrowUpRight :size="18"/>{{t('Списано','Debits')}} · {{total('outflow')}} ETH</span></div>
      </section>
      <div class="ac-grid">
        <section class="panel ac-flow">
          <h2>{{t('Рынок P2P','P2P market')}}</h2>
          <div class="ac-split"><span>{{t('Ваши завершённые сделки','Your completed deals')}}</span><b>{{data.completed}}</b></div>
          <template v-if="data.market">
            <p>{{t('Цена за ETH по последним сделкам периода','ETH price from recent trades in this period')}} · {{data.market.count}}</p>
            <strong>{{shown(data.market.average)}} ₽</strong>
            <small>{{t('Диапазон','Range')}} · {{shown(data.market.low)}} — {{shown(data.market.high)}} ₽</small>
          </template>
          <p v-else>{{t('Средняя цена и диапазон появятся после первой завершённой сделки на рынке.','The price range and average will appear after the first completed market trade.')}}</p>
          <RouterLink class="btn" to="/p2p">{{t('Перейти на рынок','Explore market')}}</RouterLink>
        </section>
        <form class="panel ac-flow" @submit.prevent="check">
          <h2><ShieldCheck :size="20"/>{{t('Проверка адреса','Address check')}}</h2>
          <p>{{t('Оценка учитывает только ваши переводы, привязанные адреса и локальные метки модератора.','The score only considers your transfers, linked addresses and local moderator labels.')}}</p>
          <input required placeholder="0x…" aria-label="Ethereum" v-model.trim="address" maxlength="42" pattern="0x[0-9a-fA-F]{40}" @input="risk=undefined"/>
          <button class="btn" :disabled="checking"><Search :size="16"/>{{t('Проверить','Check')}}</button>
          <template v-if="risk">
            <b>{{t('Риск','Risk')}} · {{risk.score}} / 100</b>
            <meter min="0" max="100" low="30" high="70" optimum="0" :value="risk.score"/>
            <p>{{risk.flag || (risk.own?t('Ваш подтверждённый адрес','Your verified address'):risk.known?t('Вы уже переводили на этот адрес','Previous recipient'):t('Новый адрес. Сверьте его с получателем.','New address. Confirm it with the recipient.'))}}</p>
          </template>
        </form>
      </div>
    </template>
    <p v-else-if="loading">{{t('Загрузка…','Loading…')}}</p>
  </section>
</template>
