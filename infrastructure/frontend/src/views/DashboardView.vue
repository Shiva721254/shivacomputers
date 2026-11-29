<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { api, errorMessage, formatTime, type Health, type Installation, type Pipeline, type Project, type Repository } from '../api'
import { useSession } from '../stores/session'

const session = useSession()
const projects = ref<Project[]>([])
const repositories = ref<Repository[]>([])
const installations = ref<Installation[]>([])
const failures = ref<{ repository: string; run: Pipeline }[]>([])
const health = ref<Health | null>(null)
const error = ref<string | null>(null)
const loading = ref(true)

const stale = computed(() => repositories.value.filter((r) => r.observation.isStale))
const lost = computed(() => repositories.value.filter((r) => r.accessState === 'AccessLost'))

onMounted(async () => {
  try {
    const [p, r, h] = await Promise.all([api.projects(), api.repositories(), api.health()])
    projects.value = p.items
    repositories.value = r.items
    health.value = h
    if (session.canAdminister) installations.value = await api.installations()
    const runs = await Promise.all(r.items.slice(0, 20).map(async (repo) => ({ repo, runs: await api.pipelines(repo.id) })))
    failures.value = runs.flatMap(({ repo, runs }) => runs.filter((x) => x.conclusion === 'Failure').map((run) => ({ repository: repo.name, run })))
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Overview</h1>
        <p class="muted">Read-only observations. Nothing here changes a repository.</p>
      </div>
      <span v-if="health" class="badge badge--synthetic">Provider: {{ health.providerMode }}</span>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
    <p v-if="loading" role="status">Loading…</p>
    <template v-else>
      <div class="grid" role="list">
        <div class="card" role="listitem"><div class="muted small">Projects</div><div class="stat">{{ projects.length }}</div></div>
        <div class="card" role="listitem"><div class="muted small">Repositories visible to you</div><div class="stat">{{ repositories.length }}</div></div>
        <div class="card" role="listitem">
          <div class="muted small">Stale observations</div><div class="stat">{{ stale.length }}</div>
          <span v-if="stale.length" class="badge badge--warn">Last-known data</span>
        </div>
        <div class="card" role="listitem">
          <div class="muted small">Access lost</div><div class="stat">{{ lost.length }}</div>
        </div>
      </div>

      <h2>Governance</h2>
      <div class="card">
        <p>Plan milestones and tasks, submit exact programme proposals and record human approvals. Grants enable <strong>previews only</strong>; nothing executes, publishes or merges in Phase 2.</p>
        <div class="actions">
          <RouterLink class="button button--secondary" to="/tasks">Tasks</RouterLink>
          <RouterLink class="button button--secondary" to="/approvals">Approvals</RouterLink>
          <RouterLink class="button button--secondary" to="/governance">Emergency stop</RouterLink>
        </div>
      </div>

      <h2>Synchronization</h2>
      <div v-if="!session.canAdminister" class="alert alert--info">Synchronization status is visible to the owner after MFA.</div>
      <div v-else class="table-wrap">
        <table>
          <caption class="sr-only">Installations</caption>
          <thead><tr><th scope="col">Account</th><th scope="col">Mode</th><th scope="col">Status</th><th scope="col">Last job</th><th scope="col">Updated</th></tr></thead>
          <tbody>
            <tr v-for="i in installations" :key="i.id">
              <td>{{ i.accountLogin }}</td>
              <td><span class="badge badge--synthetic">{{ i.providerMode }}</span></td>
              <td>{{ i.status }}</td>
              <td>{{ i.lastJob?.state ?? 'Never synchronized' }}<span v-if="i.lastJob?.lastErrorCode" class="muted small"> · {{ i.lastJob.lastErrorCode }}</span></td>
              <td>{{ formatTime(i.lastJob?.updatedAt) }}</td>
            </tr>
          </tbody>
        </table>
      </div>

      <h2>Failed CI observations</h2>
      <p v-if="!failures.length" class="muted">No failed runs observed.</p>
      <div v-else class="table-wrap">
        <table>
          <thead><tr><th scope="col">Repository</th><th scope="col">Run</th><th scope="col">Result</th><th scope="col">Observed</th></tr></thead>
          <tbody>
            <tr v-for="f in failures" :key="f.repository + f.run.externalRunId + f.run.attempt">
              <td>{{ f.repository }}</td>
              <td>{{ f.run.name }} #{{ f.run.externalRunId }} (attempt {{ f.run.attempt }})</td>
              <td><span class="badge badge--bad">✕ Failed</span></td>
              <td>{{ formatTime(f.run.observedAt) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>
