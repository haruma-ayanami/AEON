<script setup lang="ts">
import {computed,onMounted,onUnmounted,ref,watch} from 'vue'
import {ChartNoAxesCombined, CircleAlert, Clock3, RefreshCw, WalletCards} from 'lucide-vue-next'
import { api } from '../api'
import { lang, t } from '../i18n'
import type {Currency,Quotes,Portfolio,QuoteHistory,MarketSummary} from './marketTypes'
import './marketOverview.css'

const quotes=ref<Quotes>(),portfolio=ref<Portfolio>(),summary=ref<MarketSummary>()
const quoteError=ref(''),portfolioError=ref(''),historyError=ref('')
const currency=ref<Currency>('USD'),selected=ref(0),days=ref(7)
const history=ref<QuoteHistory>(),cursor=ref(-1)
const loading=ref(false),historyLoading=ref(false),portfolioLoading=ref(false)
const locale=computed(()=>lang.value==='ru'?'ru-RU':'en-US')
const quote=computed(()=>quotes.value?.prices.find(q=>q.assetId===selected.value))
const assetSummary=computed(()=>summary.value?.assets.find(a=>a.assetId===selected.value))
const current=computed(()=>currency.value==='USD'?quote.value?.usd:quote.value?.rub)
const total=computed(()=>!portfolio.value?.positions.length?null:currency.value==='USD'?portfolio.value.totals.usd:portfolio.value.totals.rub)
const points=computed(()=>(history.value?.points??[]).filter(p=>
  Number.isFinite(Number(currency.value==='USD'?p.usd:p.rub))&&Number(currency.value==='USD'?p.usd:p.rub)>0))
const sampleValue=(i:number)=>Number(currency.value==='USD'?points.value[i].usd:points.value[i].rub)
const chartMin=computed(()=>Math.min(...points.value.map((_,i)=>sampleValue(i))))
const chartMax=computed(()=>Math.max(...points.value.map((_,i)=>sampleValue(i))))
const spread=computed(()=>Math.max(chartMax.value-chartMin.value,chartMax.value*.002,1e-10))
const x=(i:number)=>points.value.length===1?400:i*800/(points.value.length-1)
const y=(i:number)=>178-(sampleValue(i)-chartMin.value+spread.value*.1)/spread.value*140
const line=computed(()=>points.value.map((_,i)=>(i?'L':'M')+x(i)+' '+y(i)).join(' '))
const sampleIndex=computed(()=>cursor.value>=0?Math.min(cursor.value,points.value.length-1):points.value.length-1)
const sample=computed(()=>points.value[sampleIndex.value])
const samplePrice=computed(()=>sample.value?(currency.value==='USD'?sample.value.usd:sample.value.rub):null)
const visiblePositions=computed(()=>portfolio.value?.positions??[])
const quotedPositions=computed(()=>visiblePositions.value.filter(p=>Number(valueOf(p))>0))
const quotedSum=computed(()=>quotedPositions.value.reduce((sum,p)=>sum+Number(valueOf(p)),0))
const largest=computed(()=>[...quotedPositions.value].sort((a,b)=>Number(valueOf(b))-Number(valueOf(a)))[0])
const largestShare=computed(()=>largest.value&&quotedSum.value>0?
  Math.round(Number(valueOf(largest.value))/quotedSum.value*100):null)
function valueOf(p:Portfolio['positions'][number]){return currency.value==='USD'?p.usdValue:p.rubValue}
function colorOf(id:number){return 'var(--mo-color-'+(visiblePositions.value.findIndex(p=>p.assetId===id)%5)+')'}
function money(value:string|null|undefined){
  if(value==null||!Number.isFinite(Number(value)))return '—'
  const n=Number(value)
  return n.toLocaleString(locale.value,{style:'currency',currency:currency.value,
    minimumFractionDigits:2,maximumFractionDigits:n!==0&&Math.abs(n)<.01?8:2})
}
function quantity(value:string|null){
  if(value===null)return t('awaitingSync')
  // Keep the server decimal string intact. Only the decimal separator is localized.
  return lang.value==='ru'?value.replace('.',','):value
}
function percent(value:number){
  return value.toLocaleString(locale.value,{maximumFractionDigits:Math.abs(value)<.01?6:2,signDisplay:'exceptZero'})+'%'
}
function when(value?:string|null){
  if(!value||!Number.isFinite(Date.parse(value)))return '—'
  return new Date(value).toLocaleString(locale.value,{month:'short',day:'numeric',hour:'2-digit',minute:'2-digit'})
}
const feedStatus=computed(()=>quoteError.value?'unavailable':quotes.value?.status??'unavailable')
const status=computed(()=>({
  live:t('quotesUpdated'),
  stale:t('quotesAreStale'),
  unavailable:t('sourceUnavailable'),
  disabled:t('quotesAreDisabled')
}[feedStatus.value]))
let revision=0,historyRevision=0
async function load(){
  const version=++revision
  loading.value=true
  quoteError.value=''
  portfolioError.value=''
  portfolioLoading.value=true
  const results=await Promise.allSettled([
    api<Quotes>('/market/prices'),api<Portfolio>('/market/portfolio'),api<MarketSummary>('/market/summary')
  ])
  if(version!==revision)return
  const [prices,holdings,stats]=results
  if(prices.status==='fulfilled'){
    const previous=selected.value
    quotes.value=prices.value
    if(!prices.value.prices.some(q=>q.assetId===selected.value))
      selected.value=prices.value.prices.find(q=>q.usd!=null)?.assetId??prices.value.prices[0]?.assetId??0
    if(selected.value===previous)void loadHistory()
  }else quoteError.value=(prices.reason as Error).message
  if(holdings.status==='fulfilled')portfolio.value=holdings.value
  else portfolioError.value=(holdings.reason as Error).message
  if(stats.status==='fulfilled')summary.value=stats.value
  loading.value=portfolioLoading.value=false
}
async function loadHistory(){
  const version=++historyRevision
  cursor.value=-1
  history.value=undefined
  historyError.value=''
  historyLoading.value=false
  if(!selected.value)return
  historyLoading.value=true
  try{
    const result=await api<QuoteHistory>('/market/history?assetId='+selected.value+'&days='+days.value)
    if(version===historyRevision)history.value=result
  }catch(e){if(version===historyRevision)historyError.value=(e as Error).message}
  finally{if(version===historyRevision)historyLoading.value=false}
}
function track(e:PointerEvent){
  const rect=(e.currentTarget as SVGSVGElement).getBoundingClientRect()
  cursor.value=Math.max(0,Math.min(points.value.length-1,Math.round((e.clientX-rect.left)/rect.width*(points.value.length-1))))
}
watch([selected,days],loadHistory)
let poll=0
onMounted(()=>{
  void load()
  poll=window.setInterval(()=>{if(!document.hidden&&!loading.value)void load()},60000)
})
onUnmounted(()=>{revision++;historyRevision++;clearInterval(poll)})
</script>
<template>
  <section class="market-overview" :aria-label="t('referencePricesAndNetworkPortfolio')">
    <header class="mo-heading">
      <div><p class="eyebrow">{{t('marketData')}}</p><h2>{{t('referencePrices')}}</h2></div>
      <div class="row"><div class="mo-currency" role="group" :aria-label="t('referenceCurrency')">
        <button v-for="c in (['USD','RUB'] as const)" :key="c" :aria-pressed="currency===c" :class="{active:currency===c}" @click="currency=c">{{c}}</button>
      </div><button class="icon-btn" :disabled="loading" :aria-label="t('refreshQuotes')" @click="load"><RefreshCw :size="18" :class="{spin:loading}"/></button></div>
    </header>
    <div class="mo-reference"><CircleAlert :size="17"/><p>{{t('illustrativeValuationUsingMainnetReferencePricesTestAssetsHave')}}</p></div>
    <div v-if="quoteError" class="alert" role="alert">{{quoteError}}<button class="btn" :disabled="loading" @click="load">{{t('retry')}}</button></div>
    <div class="mo-state" v-if="quotes"><span class="mo-indicator" :class="{live:feedStatus==='live'}"/><b>{{status}}</b><span>{{quotes.source}}</span><span class="row"><Clock3 :size="13"/>{{when(quotes.updatedAt)}}</span></div>
    <p v-if="feedStatus==='disabled'" class="muted">{{t('marketCollectionIsDisabledOnTheServerStoredHistory')}}</p>
    <p v-else-if="feedStatus==='stale'||feedStatus==='unavailable'" class="muted">{{t('lastStoredValuesAreShownWhenAvailableFreshData')}}</p>
    <div class="mo-quotes" v-if="quotes?.prices.length">
      <button class="panel mo-quote" v-for="q in quotes.prices" :key="q.assetId" :class="{selected:q.assetId===selected}" :aria-pressed="q.assetId===selected" @click="selected=q.assetId">
        <span class="mo-quote-top"><b>{{q.symbol}}</b><small>{{q.network.replaceAll('_',' ')}}</small></span>
        <strong>{{money(currency==='USD'?q.usd:q.rub)}}</strong>
        <span v-if="q.usd==null" class="muted">{{t('noQuote')}}</span>
        <span v-else-if="q.change24h!=null" :class="q.change24h>=0?'ac-good':'mo-negative'">{{percent(q.change24h)}} <small>24 {{t('h')}} · USD</small></span>
        <small v-else>{{t('24hChangeUnavailable')}}</small>
        <small v-if="q.isStale||quoteError" class="mo-stale">{{t('storedQuote')}} · {{when(q.updatedAt)}}</small>
      </button>
    </div>
    <div v-else class="panel mo-empty"><ChartNoAxesCombined/><p>{{loading?t('loadingSourceStatus'):t('noQuotesYetValuesAppearAfterTheFirstSuccessful')}}</p></div>
    <div class="mo-grid">
      <section class="panel ac-flow">
        <div class="ac-split"><h3>{{quote?.symbol??'—'}} · {{t('priceHistory')}}</h3><div class="ac-tabs"><button v-for="n in [1,7,30,90]" :key="n" :class="{active:days===n}" @click="days=n">{{n}} {{t('d')}}</button></div></div>
        <div v-if="historyError" class="alert" role="alert">{{historyError}}<button @click="loadHistory">{{t('retry')}}</button></div>
        <div v-else-if="historyLoading" class="mo-empty" role="status">{{t('loadingHistory')}}</div>
        <template v-else-if="points.length">
          <div class="ac-split"><strong>{{money(samplePrice??current)}}</strong><small>{{when(sample?.at)}}</small></div>
          <svg viewBox="0 0 800 200" preserveAspectRatio="none" class="mo-chart" @pointermove="track" @pointerleave="cursor=-1" role="img" :aria-label="t('collectedPriceHistory')">
            <defs><linearGradient id="mo-price-fill" x1="0%" y1="0%" x2="0%" y2="100%"><stop stop-color="currentColor" stop-opacity=".2"/><stop offset="1" stop-color="currentColor" stop-opacity="0"/></linearGradient></defs>
            <line v-for="n in 4" :key="n" x1="0" x2="800" :y1="n*40" :y2="n*40" stroke="var(--line)" stroke-dasharray="4 5"/>
            <template v-if="points.length>1"><path :d="line+' L800 195 L0 195 Z'" fill="url(#mo-price-fill)"/><path :d="line" stroke="currentColor" vector-effect="non-scaling-stroke" stroke-width="2.5" fill="none"/></template>
            <circle :cx="x(sampleIndex)" :cy="y(sampleIndex)" r="4" fill="currentColor" vector-effect="non-scaling-stroke"/>
          </svg>
          <input v-if="points.length>1" type="range" min="0" :max="points.length-1" :value="sampleIndex" @input="cursor=Number(($event.target as HTMLInputElement).value)" :aria-label="t('selectObservation')"/>
          <div class="ac-split"><small>{{when(points[0].at)}}</small><small>{{when(points.at(-1)?.at)}}</small></div>
          <small>{{t('collectedObservationsOnly')}} · {{points.length}}</small>
        </template>
        <div v-else class="mo-empty"><ChartNoAxesCombined/><p>{{t('historyHasNotBeenCollectedYetTheChartAppears')}}</p></div>
        <div v-if="assetSummary?.trend" class="mo-statistics">
          <span>{{t('observedChangeUsd')}}<b>{{percent(assetSummary.trend.changePercent)}}</b></span>
          <small>{{t('overTheCollectedPeriod')}} · {{when(assetSummary.firstAt)}} — {{when(assetSummary.lastAt)}} · {{assetSummary.samples}} {{t('samples')}}</small>
        </div>
        <small v-else>{{t('changeStatisticsAppearOnceEnoughObservationsAreAvailableNo')}}</small>
      </section>
      <section class="panel ac-flow">
        <div class="ac-split"><h3><WalletCards :size="19"/> {{t('networkAssets')}}</h3><small>{{currency}}</small></div>
        <p>{{t('illustrativeReferenceValuation')}}</p>
        <strong class="mo-total">{{money(total)}}</strong>
        <small v-if="total==null&&visiblePositions.length">{{t('aTotalIsUnavailableWhileAssetsHaveNoQuotes')}}</small>
        <div v-if="portfolioError" class="alert" role="alert">{{portfolioError}}<button @click="load">{{t('retry')}}</button></div>
        <div v-else-if="portfolioLoading&&!portfolio" class="mo-empty">{{t('loadingBalances')}}</div>
        <div v-else-if="!visiblePositions.length" class="mo-empty"><WalletCards/><p>{{t('linkAnAddressInYourPersonalWalletToSee')}}</p><RouterLink class="btn" to="/wallet">{{t('openWallet')}}</RouterLink></div>
        <template v-else>
          <div class="mo-allocation" v-if="quotedSum>0" :aria-label="t('referenceValuationAllocation')"><span v-for="p in quotedPositions" :key="p.assetId" :style="{flex:Number(valueOf(p)),background:colorOf(p.assetId)}" :title="p.symbol+' · '+money(valueOf(p))"/></div>
          <div v-for="(p,i) in visiblePositions" :key="p.assetId" class="mo-position">
            <span class="mo-asset-dot" :style="{background:colorOf(p.assetId)}"/>
            <div class="ac-grow"><b>{{p.symbol}}</b><small>{{p.network.replaceAll('_',' ')}}</small><small>{{quantity(p.amount)}}</small></div>
            <div class="mo-position-value"><b>{{money(valueOf(p))}}</b><small v-if="valueOf(p)==null">{{p.amount==null?t('awaitingSync'):t('noQuote')}}</small><small v-else-if="p.isStale">{{t('quoteIsStale')}}</small><small v-if="p.balanceUpdatedAt" :title="t('balanceUpdate')">{{when(p.balanceUpdatedAt)}}</small></div>
          </div>
        </template>
        <div class="mo-facts" v-if="portfolio">
          <h4>{{t('basedOnObservedData')}}</h4>
          <p v-if="portfolio.unsyncedCount">{{t('awaitingSynchronization')}} · {{portfolio.unsyncedCount}}</p>
          <p v-if="portfolio.unpricedCount">{{t('positionsWithoutReferencePrices')}} · {{portfolio.unpricedCount}}</p>
          <p v-if="largest&&largestShare!==null&&largestShare>=75">{{largest.symbol}} · {{largestShare}}% {{t('ofTheQuotedPortfolioAssetsWithoutQuotesAreExcluded')}}</p>
          <p v-if="feedStatus==='stale'||feedStatus==='unavailable'">{{t('waitForFreshQuotesBeforeComparingAssets')}}</p>
          <p v-if="!portfolio.unsyncedCount&&!portfolio.unpricedCount&&feedStatus==='live'&&visiblePositions.length">{{t('allShownPositionsHaveReferenceQuotesBalanceAndPrice')}}</p>
        </div>
      </section>
    </div>
    <hr class="mo-divider"/><p class="eyebrow">{{t('internalPracticeAccountAndP2p')}}</p>
  </section>
</template>
