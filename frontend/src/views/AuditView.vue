<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, errorMessage, formatTime, type AuditEvent } from '../api'

const events = ref<AuditEvent[]>([])
const cursor = ref<string | null>(null)
const error = ref<string | null>(null)

async function load(more = false): Promise<void> {
  try {
    const page = await api.audit(more ? cursor.value ?? undefined : undefined)
    events.value = more ? [...events.value, ...page.items] : page.items
    cursor.value = page.nextCursor
  } catch (e) {
    error.value = errorMessage(e)
  }
}

onMounted(() => load())
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Audit</h1>
        <p class="muted">Append-only history. Entries cannot be edited or deleted.</p>
      </div>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
    <div v-else class="table-wrap">
      <table>
        <thead><tr><th scope="col">Time</th><th scope="col">Event</th><th scope="col">Outcome</th><th scope="col">Actor</th><th scope="col">Detail</th></tr></thead>
        <tbody>
          <tr v-for="e in events" :key="e.id">
            <td>{{ formatTime(e.createdAt) }}</td>
            <td class="mono">{{ e.eventType }}</td>
            <td><span class="badge" :class="e.outcome === 'Succeeded' ? 'badge--ok' : e.outcome === 'Denied' ? 'badge--warn' : 'badge--bad'">{{ e.outcome }}</span></td>
            <td class="small mono">{{ e.actor }}</td>
            <td class="small">{{ e.detail ?? '' }}<div class="muted">ref {{ e.correlationId }}</div></td>
          </tr>
        </tbody>
      </table>
    </div>
    <div class="actions"><button v-if="cursor" class="button button--secondary" type="button" @click="load(true)">Load older events</button></div>
  </div>
</template>
