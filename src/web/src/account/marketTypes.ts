export type Currency = 'USD' | 'RUB'
export interface Quote {
  assetId:number; symbol:string; name?:string; network:string
  usd:string|null; rub:string|null; change24h:number|null
  updatedAt:string|null; isStale:boolean
}
export interface Quotes {
  enabled:boolean; status:'live'|'stale'|'unavailable'|'disabled'; source:string
  referenceOnly:true; updatedAt:string|null; error:string|null; prices:Quote[]; isStale?:boolean
}
export interface Position {
  assetId:number; symbol:string; name?:string; network:string; amount:string|null
  usdValue:string|null; rubValue:string|null; updatedAt:string|null; balanceUpdatedAt?:string|null; isStale:boolean
}
export interface Portfolio {
  referenceOnly:true; positions:Position[]; totals:{usd:string|null;rub:string|null}
  unpricedCount:number; unsyncedCount:number
}
export interface Sample {at:string;timestamp?:string;usd:string;rub:string}
export interface QuoteHistory {assetId:number;symbol:string;points:Sample[];isStale:boolean}
export interface ObservedTrend {
  changePercent:number; meanUsd:string; minUsd:string; maxUsd:string
}
export interface MarketSummary {
  referenceOnly:true
  assets:{assetId:number;symbol:string;samples:number;firstAt:string|null;lastAt:string|null;trend:ObservedTrend|null}[]
}
