<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { X } from 'lucide-vue-next'
import { t } from '../api'

defineProps<{ title:string; busy?:boolean }>()
defineEmits<{ close:[] }>()
const dialog = ref<HTMLDialogElement>()
onMounted(() => dialog.value?.showModal())
</script>

<template>
  <Teleport to="body"><div class="p-trading">
  <dialog ref="dialog" class="p-modal" :aria-label="title"
    @cancel.prevent="!busy && $emit('close')" @click.self="!busy && $emit('close')">
    <div class="p-box p-flow">
      <div class="p-between">
        <h2>{{ title }}</h2>
        <button type="button" class="p-icon" :disabled="busy" :aria-label="t('Закрыть','Close')" @click="$emit('close')"><X /></button>
      </div>
      <slot />
    </div>
  </dialog>
  </div></Teleport>
</template>
