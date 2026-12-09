<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { api, errorMessage, formatTime, type SystemStatus } from '../api'
import { statusRows } from '../systemStatus'

const REFRESH_MS = 30_000
const status = ref<SystemStatus | null>(null)
const error = ref<string | null>(null)
let timer: ReturnType<typeof setInterval> | undefined

const rows = computed(() => (status.value ? statusRows(status.value) : []))
const overallTone = computed(() => ({ Healthy: 'ok', Degraded: 'warn', Unavailable: 'bad' })[status.value?.status ?? 'Unavailable'])

async function load(): Promise<void> {
  try {
    status.value = await api.systemStatus()
    error.value = null
  } catch (e) {
    error.value = errorMessage(e)
  }
}

onMounted(() => {
  void load()
  timer = setInterval(() => void load(), REFRESH_MS)
})
onUnmounted(() => clearInterval(timer))
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>System</h1>
        <p class="muted">Is SDM healthy on this server? Refreshes every 30 seconds.</p>
      </div>
      <span v-if="status" :class="['badge', `badge--${overallTone}`]" role="status">{{ status.status }}</span>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
    <p v-if="!status && !error" role="status">Loading…</p>
    <div v-if="status" class="table-wrap">
      <table>
        <caption class="sr-only">System status</caption>
        <thead><tr><th scope="col">Part</th><th scope="col">State</th><th scope="col">Details</th></tr></thead>
        <tbody>
          <tr v-for="row in rows" :key="row.label">
            <td>{{ row.label }}</td>
            <td><span :class="['badge', `badge--${row.tone}`]">{{ row.value }}</span></td>
            <td class="muted">{{ row.hint }}</td>
          </tr>
        </tbody>
      </table>
      <p class="muted small">
        SDM {{ status.version }} · provider {{ status.providerMode }} · checked {{ formatTime(status.checkedAt) }}
      </p>
    </div>
  </div>
</template>
