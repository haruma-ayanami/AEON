<script setup lang="ts">
import { computed } from 'vue'
import { VisXYContainer, VisLine, VisAxis, VisCrosshair, VisScatter } from '@unovis/vue'

interface Point { label: string; value: number }
const props = defineProps<{ points: Point[]; label: string }>()
const data = computed(() => props.points.filter(point => Number.isFinite(point.value)).map((point, index) => ({ ...point, index })))
type Datum = Point & { index: number }
const x = (point: Datum) => point.index
const y = (point: Datum) => point.value
const tick = (index: number) => data.value[Math.round(index)]?.label ?? ''
function tooltip(point: Datum) {
  const element = document.createElement('span')
  element.textContent = `${point.label} · ${point.value}`
  return element.outerHTML
}
</script>
<template>
  <div class="time-series" role="img" :aria-label="label">
    <VisXYContainer :data="data" :height="220">
      <VisLine :x="x" :y="y" color="var(--green)" :line-width="2.5" />
      <VisScatter v-if="data.length === 1" :x="x" :y="y" :size="6" color="var(--green)" />
      <VisAxis type="x" :tick-format="tick" :num-ticks="3" />
      <VisAxis type="y" :num-ticks="4" />
      <VisCrosshair :template="tooltip" color="var(--green)" />
    </VisXYContainer>
  </div>
</template>
<style scoped>
.time-series {min-width:0; width:100%; --vis-axis-tick-label-color:var(--muted); --vis-axis-grid-color:var(--line); --vis-axis-domain-line-color:var(--line)}
</style>
