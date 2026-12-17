<script setup lang="ts">
import { DialogContent, DialogOverlay, DialogPortal, DialogRoot, DialogTitle } from 'reka-ui'
import { X } from 'lucide-vue-next'
import { t } from '../i18n'
const props = defineProps<{ title: string; busy?: boolean }>()
const emit = defineEmits<{ close: [] }>()
function close(open: boolean) { if (!open && !props.busy) emit('close') }
function dismiss(event: Event) { if (props.busy) event.preventDefault() }
</script>
<template>
  <DialogRoot :open="true" @update:open="close">
    <DialogPortal>
      <DialogOverlay class="p-dialog-overlay" />
      <DialogContent class="p-trading p-modal p-dialog-content" :aria-describedby="undefined"
        @escape-key-down="dismiss" @interact-outside="dismiss">
        <div class="p-box p-flow">
          <div class="p-between">
            <DialogTitle as="h2">{{ title }}</DialogTitle>
            <button type="button" class="p-icon" :disabled="busy" :aria-label="t('close')" @click="close(false)"><X /></button>
          </div>
          <slot />
        </div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>
<style>
.p-dialog-overlay {position:fixed; inset:0; z-index:100; background:#050805b8; backdrop-filter:blur(4px)}
.p-dialog-content {position:fixed; top:50%; left:50%; transform:translate(-50%,-50%); z-index:101; overflow:auto}
</style>
