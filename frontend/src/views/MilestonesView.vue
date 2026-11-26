<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { formatTime } from '../api'
import { Action, gov, governanceMessage, parseCriteria, useProjectPicker, type MilestoneSummary, type RequirementRevision, type RequirementSummary } from '../governanceApi'
import { useSession } from '../stores/session'

const session = useSession()
const { projects, projectId, loadProjects } = useProjectPicker()
const milestones = ref<MilestoneSummary[]>([])
const selected = ref<MilestoneSummary | null>(null)
const requirements = ref<RequirementSummary[]>([])
const revisions = ref<RequirementRevision[]>([])
const openRequirement = ref<RequirementSummary | null>(null)
const error = ref<string | null>(null)
const reloadable = ref(false)
const notice = ref<string | null>(null)
const form = ref({ code: '', title: '', description: '' })
const req = ref({ code: '', title: '', body: '', criteria: '' })
const rev = ref({ title: '', body: '', criteria: '' })
const createAction = new Action()
const reqAction = new Action()
const revAction = new Action()

function fail(e: unknown): void {
  const m = governanceMessage(e)
  error.value = m.text
  reloadable.value = m.reload
}

async function load(): Promise<void> {
  error.value = null
  try {
    if (!projects.value.length) await loadProjects()
    if (!projectId.value) return
    milestones.value = (await gov(projectId.value).milestones()).items
    if (selected.value) await choose(milestones.value.find((m) => m.id === selected.value!.id) ?? null)
  } catch (e) {
    fail(e)
  }
}

async function choose(m: MilestoneSummary | null): Promise<void> {
  selected.value = m
  openRequirement.value = null
  requirements.value = m ? (await gov(projectId.value).requirements(m.id)).items : []
}

async function create(): Promise<void> {
  try {
    await gov(projectId.value).createMilestone(createAction.key, form.value)
    createAction.renew()
    notice.value = `Milestone ${form.value.code.toUpperCase()} created as Draft.`
    form.value = { code: '', title: '', description: '' }
    await load()
  } catch (e) {
    fail(e)
  }
}

async function transition(m: MilestoneSummary, state: string): Promise<void> {
  if (state !== 'Active' && !window.confirm(`${state === 'Closed' ? 'Close' : 'Cancel'} milestone ${m.code}? This cannot be undone.`)) return
  try {
    await gov(projectId.value).updateMilestone(new Action().key, m.id, m.version, { state })
    notice.value = `Milestone ${m.code} is now ${state}.`
    await load()
  } catch (e) {
    fail(e)
  }
}

async function createRequirement(): Promise<void> {
  if (!selected.value) return
  try {
    await gov(projectId.value).createRequirement(reqAction.key, selected.value.id, { code: req.value.code, title: req.value.title, body: req.value.body, acceptanceCriteria: parseCriteria(req.value.criteria) })
    reqAction.renew()
    notice.value = 'Requirement created (revision 1).'
    req.value = { code: '', title: '', body: '', criteria: '' }
    await choose(selected.value)
  } catch (e) {
    fail(e)
  }
}

async function openHistory(r: RequirementSummary): Promise<void> {
  openRequirement.value = r
  revisions.value = (await gov(projectId.value).revisions(r.id)).items
  const latest = revisions.value.find((x) => x.isLatest)
  rev.value = { title: latest?.title ?? '', body: latest?.body ?? '', criteria: latest?.acceptanceCriteria.map((c) => `${c.code}: ${c.text}`).join('\n') ?? '' }
}

async function revise(): Promise<void> {
  if (!openRequirement.value) return
  try {
    await gov(projectId.value).revise(revAction.key, openRequirement.value.id, { expectedLatestRevision: openRequirement.value.latestRevision, title: rev.value.title, body: rev.value.body, acceptanceCriteria: parseCriteria(rev.value.criteria) })
    revAction.renew()
    notice.value = 'New immutable revision recorded; earlier revisions are unchanged.'
    await choose(selected.value)
  } catch (e) {
    fail(e)
  }
}

watch(projectId, () => { selected.value = null; void load() })
onMounted(load)
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Milestones</h1>
        <p class="muted">Planning records. Requirements keep every revision; nothing here changes a repository.</p>
      </div>
      <label class="inline-field">Project
        <select v-model="projectId"><option v-for="p in projects" :key="p.id" :value="p.id">{{ p.code }}</option></select>
      </label>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }} <button v-if="reloadable" class="button button--secondary" type="button" @click="load">Reload</button></div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>
    <p v-if="!projects.length" class="muted">Create a project first.</p>

    <section v-if="session.canAdminister && projectId" class="card" aria-labelledby="new-milestone">
      <h2 id="new-milestone">New milestone</h2>
      <form @submit.prevent="create">
        <div class="field-row">
          <label>Code <input v-model="form.code" required maxlength="32" pattern="[A-Za-z][A-Za-z0-9\-]{1,31}" /></label>
          <label>Title <input v-model="form.title" required maxlength="160" /></label>
        </div>
        <label>Description <textarea v-model="form.description" maxlength="4000" rows="2"></textarea></label>
        <div class="actions"><button class="button" type="submit">Create milestone</button></div>
      </form>
    </section>

    <h2>Milestones</h2>
    <p v-if="!milestones.length" class="muted">No milestones yet.</p>
    <div v-else class="table-wrap">
      <table>
        <thead><tr><th scope="col">Code</th><th scope="col">Title</th><th scope="col">State</th><th scope="col">Updated</th><th scope="col"><span class="sr-only">Actions</span></th></tr></thead>
        <tbody>
          <tr v-for="m in milestones" :key="m.id" :class="{ selected: selected?.id === m.id }">
            <td class="mono">{{ m.code }}</td>
            <td>{{ m.title }}</td>
            <td><span class="badge" :class="m.state === 'Active' ? 'badge--ok' : m.state === 'Draft' ? 'badge--info' : 'badge--warn'">{{ m.state }}</span></td>
            <td>{{ formatTime(m.updatedAt) }}</td>
            <td class="actions">
              <button class="button button--secondary" type="button" @click="choose(m)">Requirements<span class="sr-only"> of {{ m.code }}</span></button>
              <template v-if="session.canAdminister">
                <button v-if="m.state === 'Draft'" class="button button--secondary" type="button" @click="transition(m, 'Active')">Activate</button>
                <button v-if="m.state === 'Active'" class="button button--secondary" type="button" @click="transition(m, 'Closed')">Close</button>
                <button v-if="m.state === 'Draft' || m.state === 'Active'" class="button button--danger" type="button" @click="transition(m, 'Cancelled')">Cancel</button>
              </template>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <section v-if="selected" class="card" aria-labelledby="req-heading">
      <h2 id="req-heading">Requirements in {{ selected.code }}</h2>
      <ul class="plain-list">
        <li v-for="r in requirements" :key="r.id">
          <span class="mono">{{ r.code }}</span> {{ r.title }} <span class="badge badge--info">revision {{ r.latestRevision }}</span>
          <button class="button button--secondary" type="button" @click="openHistory(r)">History<span class="sr-only"> of {{ r.code }}</span></button>
        </li>
      </ul>
      <form v-if="session.canAdminister" @submit.prevent="createRequirement">
        <h3>New requirement</h3>
        <div class="field-row">
          <label>Code <input v-model="req.code" required maxlength="32" /></label>
          <label>Title <input v-model="req.title" required maxlength="160" /></label>
        </div>
        <label>Text <textarea v-model="req.body" required rows="3"></textarea></label>
        <label>Acceptance criteria <span class="muted small">one per line, “AC-1: text”</span><textarea v-model="req.criteria" required rows="3"></textarea></label>
        <div class="actions"><button class="button" type="submit">Create requirement</button></div>
      </form>
    </section>

    <section v-if="openRequirement" class="card" aria-labelledby="history-heading">
      <h2 id="history-heading">{{ openRequirement.code }} — revision history</h2>
      <article v-for="r in revisions" :key="r.id" class="revision">
        <h3>Revision {{ r.revision }} <span v-if="r.isLatest" class="badge badge--ok">latest</span></h3>
        <p class="muted small">Digest <span class="mono">{{ r.contentDigest }}</span> · {{ formatTime(r.createdAt) }}</p>
        <p class="prewrap">{{ r.body }}</p>
        <ul><li v-for="c in r.acceptanceCriteria" :key="c.code"><span class="mono">{{ c.code }}</span> {{ c.text }}</li></ul>
      </article>
      <form v-if="session.canAdminister" @submit.prevent="revise">
        <h3>New revision (expects revision {{ openRequirement.latestRevision }})</h3>
        <label>Title <input v-model="rev.title" required maxlength="160" /></label>
        <label>Text <textarea v-model="rev.body" required rows="3"></textarea></label>
        <label>Acceptance criteria <textarea v-model="rev.criteria" required rows="3"></textarea></label>
        <div class="actions"><button class="button" type="submit">Record revision</button></div>
      </form>
    </section>
  </div>
</template>
