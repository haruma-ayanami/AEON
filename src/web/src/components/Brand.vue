<template>
  <span class="brand"><span aria-hidden="true"><i v-for="i in 9" :key="i"></i></span>AEON</span>
</template>
<style scoped>
.brand {display:inline-flex; align-items:center; gap:11px; font:660 22px var(--display); letter-spacing:.025em; color:inherit}
.brand span {display:grid; grid-template-columns:repeat(3,1fr); gap:2px; width:25px; aspect-ratio:1}
.brand i {background:currentColor; border-radius:1px}
.brand i:first-child {background:#b6f36b}
.brand i:nth-child(5) {visibility:hidden}
</style>
