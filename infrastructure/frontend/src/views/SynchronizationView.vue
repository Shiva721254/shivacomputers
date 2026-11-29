<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { api, errorMessage, formatTime, type Installation, type SyncJob } from '../api'
import { useSession } from '../stores/session'

const session = useSession()
const installations = ref<Installation[]>([])
const job = ref<SyncJob | null>(null)
const error = ref<string | null>(null)
const busy = ref(false)
let timer: number | undefined

async function load(): Promise<void> {
  try {
    installations.value = await api.installations()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function poll(id: string): Promise<void> {
  job.value = await api.job(id)
  if (['Queued', 'Running', 'Retrying'].includes(job.value.state)) {
    timer = window.setTimeout(() => void poll(id), 2000)
  } else {
    busy.value = false
    await load()
  }
}

async function synchronize(installation: Installation): Promise<void> {
  error.value = null
  busy.value = true
  try {
    const accepted = await api.sync(installation.id, crypto.randomUUID())
    await poll(accepted.jobId)
  } catch (e) {
    error.value = errorMessage(e)
    busy.value = false
  }
}

onMounted(() => { if (session.canAdminister) void load() })
onBeforeUnmount(() => window.clearTimeout(timer))
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Synchronization</h1>
        <p class="muted">Durable, read-only synchronization of installations. Jobs survive restarts.</p>
      </div>
    </div>
    <div v-if="!session.canAdminister" class="alert alert--info">Only the owner, signed in with MFA, can view and start synchronization.</div>
    <template v-else>
      <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
      <div class="table-wrap">
        <table>
          <thead><tr><th scope="col">Account</th><th scope="col">Provider</th><th scope="col">Status</th><th scope="col">Repositories</th><th scope="col">Last job</th><th scope="col"><span class="sr-only">Actions</span></th></tr></thead>
          <tbody>
            <tr v-for="i in installations" :key="i.id">
              <td>{{ i.accountLogin }}<div class="small muted">Installation {{ i.installationId }}</div></td>
              <td><span class="badge badge--synthetic">{{ i.providerMode }}</span></td>
              <td>{{ i.status }}</td>
              <td>{{ i.repositoryCount }}</td>
              <td>{{ i.lastJob?.state ?? '—' }} <span class="small muted">{{ formatTime(i.lastJob?.updatedAt) }}</span></td>
              <td><button class="button" type="button" :disabled="busy" @click="synchronize(i)">Synchronize now</button></td>
            </tr>
          </tbody>
        </table>
      </div>
      <section v-if="job" class="card" aria-live="polite">
        <h2>Job {{ job.id.slice(0, 8) }}</h2>
        <p>State: <strong>{{ job.state }}</strong> · attempts {{ job.attempts }}<span v-if="job.lastErrorCode"> · {{ job.lastErrorCode }}</span></p>
        <p v-if="job.lastRun" class="small muted">Last run: {{ job.lastRun.disposition ?? 'running' }} · complete inventory: {{ job.lastRun.completeInventory ? 'yes' : 'no' }} · finished {{ formatTime(job.lastRun.finishedAt) }}</p>
        <p v-if="job.state === 'Queued'" class="small muted">Waiting for the sync worker.</p>
      </section>
    </template>
  </div>
</template>
