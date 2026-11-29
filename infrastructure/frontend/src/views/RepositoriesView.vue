<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, errorMessage, formatTime, shortSha, type Pipeline, type PullRequest, type RefObs, type Repository } from '../api'

const repositories = ref<Repository[]>([])
const selected = ref<Repository | null>(null)
const refs = ref<RefObs[]>([])
const pulls = ref<PullRequest[]>([])
const pipelines = ref<Pipeline[]>([])
const error = ref<string | null>(null)

function accessClass(state: string): string {
  if (state === 'Accessible') return 'badge--ok'
  if (state === 'AccessLost' || state === 'Suspended') return 'badge--bad'
  return 'badge--warn'
}

function conclusionClass(c: string): string {
  return c === 'Success' ? 'badge--ok' : c === 'Failure' || c === 'TimedOut' ? 'badge--bad' : 'badge--info'
}

function conclusionLabel(p: Pipeline): string {
  if (p.status !== 'Completed') return `… ${p.status}`
  return p.conclusion === 'Success' ? '✓ Success' : p.conclusion === 'Failure' ? '✕ Failed' : p.conclusion
}

async function open(repository: Repository): Promise<void> {
  selected.value = repository
  error.value = null
  try {
    ;[refs.value, pulls.value, pipelines.value] = await Promise.all([api.refs(repository.id), api.pullRequests(repository.id), api.pipelines(repository.id)])
  } catch (e) {
    error.value = errorMessage(e)
  }
}

onMounted(async () => {
  try {
    repositories.value = (await api.repositories()).items
  } catch (e) {
    error.value = errorMessage(e)
  }
})
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Repositories</h1>
        <p class="muted">Observed by the read-only observer. Identity is the immutable provider ID; names may change.</p>
      </div>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
    <p v-if="!repositories.length" class="muted">No repositories visible to you. The owner associates repositories with projects.</p>
    <div v-else class="table-wrap">
      <table>
        <thead><tr><th scope="col">Repository</th><th scope="col">Access</th><th scope="col">Default branch</th><th scope="col">Observed</th><th scope="col">Projects</th></tr></thead>
        <tbody>
          <tr v-for="r in repositories" :key="r.id" :class="{ selected: selected?.id === r.id }">
            <td>
              <button class="button button--secondary" type="button" :aria-pressed="selected?.id === r.id" @click="open(r)">{{ r.name }}</button>
              <div class="small muted">ID {{ r.externalId }} · {{ r.visibility }}</div>
            </td>
            <td><span class="badge" :class="accessClass(r.accessState)">{{ r.accessState }}</span></td>
            <td class="mono">{{ r.defaultBranch }}</td>
            <td>
              {{ formatTime(r.observation.observedAt) }}
              <div><span class="badge badge--synthetic">{{ r.observation.providerMode }}</span>
                <span v-if="r.observation.isStale" class="badge badge--warn">Stale</span></div>
            </td>
            <td>{{ r.projectCodes.join(', ') || '—' }}</td>
          </tr>
        </tbody>
      </table>
    </div>

    <section v-if="selected" aria-labelledby="detail-heading">
      <h2 id="detail-heading">{{ selected.name }}</h2>
      <div class="split">
        <div class="card">
          <h2>Branches</h2>
          <ul><li v-for="b in refs" :key="b.name"><span class="mono">{{ b.name }}</span> → <span class="mono">{{ shortSha(b.commitSha) }}</span></li></ul>
        </div>
        <div class="card">
          <h2>Pull requests</h2>
          <ul><li v-for="p in pulls" :key="p.number">#{{ p.number }} {{ p.title }} <span class="badge badge--info">{{ p.state }}</span></li></ul>
        </div>
      </div>
      <h2>CI runs</h2>
      <div class="table-wrap">
        <table>
          <thead><tr><th scope="col">Run</th><th scope="col">Commit</th><th scope="col">Result</th><th scope="col">Observed</th></tr></thead>
          <tbody>
            <tr v-for="p in pipelines" :key="p.externalRunId + '-' + p.attempt">
              <td>{{ p.name }} #{{ p.externalRunId }} · attempt {{ p.attempt }}</td>
              <td class="mono">{{ shortSha(p.headSha) }}</td>
              <td><span class="badge" :class="conclusionClass(p.conclusion)">{{ conclusionLabel(p) }}</span></td>
              <td>{{ formatTime(p.observedAt) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</template>
