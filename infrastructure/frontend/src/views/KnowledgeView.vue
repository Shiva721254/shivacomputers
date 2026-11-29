<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { formatTime } from '../api'
import { Action, gov, governanceMessage, PLANNING_BANNER, STALE_BANNER, toMarkdown, type HandoffExport, useProjectPicker, type ArchitectureDecision, type Handoff, type HandoffSummary, type Risk } from '../governanceApi'
import { useSession } from '../stores/session'

const session = useSession()
const { projects, projectId, loadProjects } = useProjectPicker()
const decisions = ref<ArchitectureDecision[]>([])
const risks = ref<Risk[]>([])
const handoffs = ref<HandoffSummary[]>([])
const handoff = ref<Handoff | null>(null)
const exported = ref<string | null>(null)
const exportDoc = ref<HandoffExport | null>(null)
const error = ref<string | null>(null)
const reloadable = ref(false)
const notice = ref<string | null>(null)
const adr = ref({ code: '', title: '', context: '', decision: '', consequences: '', supersedesId: '' })
const risk = ref({ code: '', title: '', description: '', likelihood: 3, impact: 3, treatment: '' })
const disposition = ref('')
const note = ref({ summary: '', nextAction: '', label: '', reference: '' })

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
    const g = gov(projectId.value)
    decisions.value = (await g.decisions()).items
    risks.value = (await g.risks()).items
    handoffs.value = (await g.handoffs()).items
  } catch (e) {
    fail(e)
  }
}

async function act(message: string, fn: () => Promise<unknown>): Promise<void> {
  error.value = null
  try {
    await fn()
    notice.value = message
    await load()
  } catch (e) {
    fail(e)
  }
}

const createAdr = () => act('Decision recorded.', () => gov(projectId.value).createDecision(new Action().key, { ...adr.value, supersedesId: adr.value.supersedesId || null }))
const createRisk = () => act('Risk recorded as Open.', () => gov(projectId.value).createRisk(new Action().key, { ...risk.value, taskId: null, ownerId: session.me!.id, dueAt: null }))
const setRisk = (r: Risk, state: string) => act(`Risk ${r.code} is now ${state}.`, () => gov(projectId.value).updateRisk(new Action().key, r.id, r.version, { state, dispositionReason: disposition.value || undefined }))
const createHandoff = () => act('Handoff checkpoint recorded (immutable).', () => gov(projectId.value).createHandoff(new Action().key, {
  taskId: null, grantId: null, summary: note.value.summary, nextAction: note.value.nextAction,
  evidenceReferences: note.value.reference ? [{ label: note.value.label || 'Reference', reference: note.value.reference, digest: null }] : [],
}))

async function openHandoff(id: string): Promise<void> {
  try {
    handoff.value = await gov(projectId.value).handoff(id)
    exported.value = null
    exportDoc.value = null
  } catch (e) {
    fail(e)
  }
}

async function exportHandoff(): Promise<void> {
  if (!handoff.value) return
  exported.value = null
  exportDoc.value = null
  error.value = null
  reloadable.value = false
  notice.value = null
  try {
    exportDoc.value = await gov(projectId.value).exportHandoff(handoff.value.id)
    exported.value = JSON.stringify(exportDoc.value, null, 2)
  } catch (e) {
    fail(e)
  }
}

async function copy(): Promise<void> {
  if (!exported.value) return
  error.value = null
  notice.value = null
  try {
    await navigator.clipboard.writeText(toMarkdown(JSON.parse(exported.value), exportDoc.value?.banner ?? PLANNING_BANNER))
    notice.value = 'Copied the complete checkpoint export as Markdown.'
  } catch {
    error.value = 'Copying failed; select the complete document below and copy it manually.'
  }
}

watch(projectId, () => { handoff.value = null; void load() })
onMounted(load)
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Knowledge</h1>
        <p class="muted">Architecture decisions, risks and handoff checkpoints. References are metadata only and are never fetched or verified.</p>
      </div>
      <label class="inline-field">Project
        <select v-model="projectId"><option v-for="p in projects" :key="p.id" :value="p.id">{{ p.code }}</option></select>
      </label>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }} <button v-if="reloadable" class="button button--secondary" type="button" @click="load">Reload</button></div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>

    <h2>Architecture decisions</h2>
    <article v-for="d in decisions" :key="d.id" class="card revision">
      <h3><span class="mono">{{ d.code }}</span> r{{ d.revision }} · {{ d.title }} <span v-if="d.isLatest" class="badge badge--ok">current</span><span v-else class="badge badge--warn">superseded</span></h3>
      <p class="prewrap"><strong>Decision:</strong> {{ d.decision }}</p>
      <p class="muted small">{{ formatTime(d.createdAt) }}</p>
    </article>
    <form v-if="session.canAdminister && projectId" class="card" @submit.prevent="createAdr">
      <h3>Record a decision</h3>
      <div class="field-row">
        <label>Code <input v-model="adr.code" required maxlength="32" /></label>
        <label>Title <input v-model="adr.title" required maxlength="160" /></label>
        <label>Supersedes <select v-model="adr.supersedesId"><option value="">Nothing (new code)</option><option v-for="d in decisions.filter((x) => x.isLatest)" :key="d.id" :value="d.id">{{ d.code }} r{{ d.revision }}</option></select></label>
      </div>
      <label>Context <textarea v-model="adr.context" required rows="2"></textarea></label>
      <label>Decision <textarea v-model="adr.decision" required rows="2"></textarea></label>
      <label>Consequences <textarea v-model="adr.consequences" required rows="2"></textarea></label>
      <div class="actions"><button class="button" type="submit">Record decision</button></div>
    </form>

    <h2>Risks</h2>
    <div v-if="risks.length" class="table-wrap">
      <table>
        <thead><tr><th scope="col">Code</th><th scope="col">Title</th><th scope="col">Score</th><th scope="col">State</th><th scope="col"><span class="sr-only">Actions</span></th></tr></thead>
        <tbody>
          <tr v-for="r in risks" :key="r.id">
            <td class="mono">{{ r.code }}</td><td>{{ r.title }}</td><td>{{ r.score }} ({{ r.likelihood }}×{{ r.impact }})</td>
            <td><span class="badge" :class="r.state === 'Open' ? 'badge--warn' : 'badge--info'">{{ r.state }}</span><span v-if="r.dispositionReason" class="muted small"> · {{ r.dispositionReason }}</span></td>
            <td v-if="session.canAdminister" class="actions">
              <button v-if="r.state === 'Open'" class="button button--secondary" type="button" @click="setRisk(r, 'Mitigating')">Mitigating</button>
              <button v-if="r.state !== 'Closed'" class="button button--secondary" type="button" :disabled="!disposition" @click="setRisk(r, 'Accepted')">Accept</button>
              <button v-if="r.state !== 'Closed'" class="button button--secondary" type="button" :disabled="!disposition" @click="setRisk(r, 'Closed')">Close</button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
    <label v-if="session.canAdminister && risks.length">Disposition reason (needed to accept or close) <input v-model="disposition" maxlength="1000" /></label>
    <form v-if="session.canAdminister && projectId" class="card" @submit.prevent="createRisk">
      <h3>Record a risk</h3>
      <div class="field-row">
        <label>Code <input v-model="risk.code" required maxlength="32" /></label>
        <label>Title <input v-model="risk.title" required maxlength="160" /></label>
        <label>Likelihood (1–5) <input v-model.number="risk.likelihood" type="number" min="1" max="5" required /></label>
        <label>Impact (1–5) <input v-model.number="risk.impact" type="number" min="1" max="5" required /></label>
      </div>
      <label>Description <textarea v-model="risk.description" required rows="2"></textarea></label>
      <label>Treatment <textarea v-model="risk.treatment" required rows="2"></textarea></label>
      <div class="actions"><button class="button" type="submit">Record risk</button></div>
    </form>

    <h2>Handoff checkpoints</h2>
    <ul class="plain-list">
      <li v-for="h in handoffs" :key="h.id"><span class="mono">{{ h.snapshotDigest.slice(0, 16) }}</span> · {{ formatTime(h.createdAt) }}
        <button class="button button--secondary" type="button" @click="openHandoff(h.id)">Open</button>
      </li>
    </ul>
    <section v-if="handoff" class="card" aria-labelledby="handoff-heading">
      <h3 id="handoff-heading">Checkpoint <span class="mono">{{ handoff.snapshotDigest }}</span></h3>
      <p class="prewrap">{{ handoff.summary }}</p>
      <p class="prewrap"><strong>Next:</strong> {{ handoff.nextAction }}</p>
      <ul class="small"><li v-for="r in handoff.evidenceReferences" :key="r.reference">{{ r.label }}: <span class="mono">{{ r.reference }}</span> <span class="badge badge--warn">not verified</span></li></ul>
      <p class="muted small">{{ handoff.provenance }}</p>
      <div v-if="session.canAdminister" class="actions"><button class="button button--secondary" type="button" @click="exportHandoff">Export</button></div>
      <div v-if="exportDoc && exported" class="export">
        <p :class="['export-banner', exportDoc.banner.startsWith(STALE_BANNER) ? 'export-banner--stale' : '']">{{ exportDoc.banner }}</p>
        <p class="small">Export digest <span class="mono" aria-label="Export digest">{{ exportDoc.exportDigest }}</span> — integrity hash over the whole document except this field; not a signature and not an authorization.</p>
        <h4>Checkpoint (immutable)</h4>
        <pre class="doc">{{ JSON.stringify(exportDoc.handoff, null, 2) }}</pre>
        <h4>{{ exportDoc.current?.label ?? 'Current context (not approved)' }}</h4>
        <pre class="doc">{{ JSON.stringify(exportDoc.current, null, 2) }}</pre>
        <details><summary>Complete document (as copied)</summary><pre class="doc">{{ exported }}</pre></details>
        <button class="button button--secondary" type="button" @click="copy">Copy as Markdown</button>
      </div>
    </section>
    <form v-if="session.canAdminister && projectId" class="card" @submit.prevent="createHandoff">
      <h3>Record a checkpoint</h3>
      <label>Summary <textarea v-model="note.summary" required rows="3"></textarea></label>
      <label>Next action <textarea v-model="note.nextAction" required rows="2"></textarea></label>
      <div class="field-row">
        <label>Evidence label <input v-model="note.label" maxlength="120" /></label>
        <label>Evidence reference (not fetched) <input v-model="note.reference" maxlength="300" /></label>
      </div>
      <div class="actions"><button class="button" type="submit">Record checkpoint</button></div>
    </form>
  </div>
</template>
