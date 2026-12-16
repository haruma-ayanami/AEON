<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue'

// Bayer shading and graticules from the AEON AuthArt design.
const canvas = ref<HTMLCanvasElement>()
let frame = 0
onMounted(() => {
  const ctx = canvas.value?.getContext('2d')
  if (!ctx) return
  const bayer = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
  const n = 52
  const samples: Array<{x:number;y:number;lon:number;lat:number;light:number;shade:string}> = []
  for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) {
    const nx = ((x + .5) / n) * 2 - 1
    const ny = ((y + .5) / n) * 2 - 1
    const r2 = nx * nx + ny * ny
    if (r2 > 1) continue
    const nz = Math.sqrt(1 - r2)
    const light = Math.max(0, nx * -.55 + ny * -.6 + nz * .58)
    const on = light * .93 + .07 > (bayer[y % 4][x % 4] + .5) / 16
    samples.push({
      x: x * 20 + 2, y: y * 20 + 2, lon: Math.atan2(nx, nz), lat: Math.asin(ny), light,
      shade: on ? 'rgba(233,245,222,' + (.18 + .55 * light) + ')' : 'rgba(214,246,198,.065)'
    })
  }
  const motion = matchMedia('(prefers-reduced-motion: reduce)')
  let last = -Infinity
  function draw(time: number) {
    if (!motion.matches) frame = requestAnimationFrame(draw)
    if (!ctx || time - last < 80) return
    last = time
    ctx.clearRect(0, 0, 1040, 1040)
    for (const p of samples) {
      const grid = Math.min(Math.abs(Math.sin(p.lon * 6 + time * .00018)), Math.abs(Math.sin(p.lat * 6))) < .14
      ctx.fillStyle = grid ? 'rgba(182,243,107,' + (.2 + p.light * .85) + ')' : p.shade
      ctx.fillRect(p.x, p.y, 16, 16)
    }
  }
  draw(0)
})
onUnmounted(() => cancelAnimationFrame(frame))
</script>
<template><canvas ref="canvas" width="1040" height="1040" aria-hidden="true" /></template>
