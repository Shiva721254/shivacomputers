<script setup lang="ts">
import { ref } from 'vue'
import { api } from '../api/client'
import { t } from '../i18n'
import { companyPath } from '../stores/session'

const props = defineProps<{ purchaseId: number; documentId: number | null }>()
const emit = defineEmits<{ done: [] }>()

// Phone photos are 2-5 MB; the JSON upload adds a third, so stay well below server limits.
const MAX_BYTES = 6 * 1024 * 1024
const message = ref('')

function toBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '')
    reader.onerror = () => reject(reader.error)
    reader.readAsDataURL(file)
  })
}

async function upload(event: Event): Promise<void> {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file) {
    return
  }
  if (file.size > MAX_BYTES) {
    message.value = t('fileTooLarge')
    return
  }
  try {
    await api('POST', companyPath(`/purchases/${props.purchaseId}/document`), { name: file.name, data: await toBase64(file) })
    emit('done')
  } catch {
    message.value = t('uploadFailed')
  }
}
</script>

<template>
  <a v-if="documentId" :href="`/api${companyPath(`/documents/${documentId}`)}`" target="_blank" rel="noopener">{{ t('viewReceipt') }}</a>
  <label v-else class="link file-button">{{ t('attachReceipt') }}<input type="file" accept="application/pdf,image/jpeg,image/png,image/webp" capture="environment" hidden @change="upload" /></label>
  <span v-if="message" class="muted"> {{ message }}</span>
</template>
