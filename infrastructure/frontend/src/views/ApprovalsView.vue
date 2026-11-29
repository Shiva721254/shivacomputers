<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { formatTime } from '../api'
import {
  Action, gov, governanceMessage, type AssignmentExport, parseInventory, PLANNING_BANNER, STALE_BANNER, toMarkdown, useProjectPicker,
  type Evaluation, type GrantDetail, type GrantSummary, type ProposalDetail, type ProposalSummary, type Task, type TaskSummary,
} from '../governanceApi'
import { useSession } from '../stores/session'

const session = useSession()
const { projects, projectId, loadProjects } = useProjectPicker()
const proposals = ref<ProposalSummary[]>([])
const grants = ref<GrantSummary[]>([])
const readyTasks = ref<TaskSummary[]>([])
const taskDetails = ref<Task[]>([])
const proposal = ref<ProposalDetail | null>(null)
const grant = ref<GrantDetail | null>(null)
const evaluation = ref<Evaluation | null>(null)
const exported = ref<string | null>(null)
const exportBanner = ref('')
const exportDoc = ref<AssignmentExport | null>(null)
const error = ref<string | null>(null)
const reloadable = ref(false)
const notice = ref<string | null>(null)
const acknowledged = ref(false)
const reason = ref('')
const form = ref({ code: '', taskIds: [] as string[], durationHours: 24, bindingKey: '', scope: '', target: 'feature/', operations: ['LocalImplement'] as string[] })
const preview = ref({ taskId: '', operation: 'LocalImplement', bindingKey: '', targetRef: '', inventory: '' })
const submitAction = new Action()
let approveAction = new Action()

const forbidden = ref(false)
const bindingKeys = computed(() => [...new Set(taskDetails.value.flatMap((t) => (t.repositoryBindings ?? []).map((b) => b.bindingKey)))])
const issuedAt = computed(() => (session.me ? new Date(session.me.sessionIssuedAt) : null))
const recent = computed(() => issuedAt.value !== null && Date.now() - issuedAt.value.getTime() < 10 * 60 * 1000)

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
    readyTasks.value = (await g.tasks({ state: 'Ready' })).items
    try {
      proposals.value = (await g.proposals()).items
      grants.value = (await g.grants()).items
      forbidden.value = false
    } catch {
      forbidden.value = true
      proposals.value = []
      grants.value = []
    }
  } catch (e) {
    fail(e)
  }
}

watch(() => form.value.taskIds, async (ids) => {
  taskDetails.value = await Promise.all(ids.map((id) => gov(projectId.value).task(id)))
  if (!bindingKeys.value.includes(form.value.bindingKey)) form.value.bindingKey = bindingKeys.value[0] ?? ''
}, { deep: true })

function scopeEntries() {
  return form.value.scope.split('\n').map((l) => l.trim()).filter(Boolean).map((l) => {
    const parts = l.split(/\s+/)
    const kind = parts[0] ?? ''
    return kind === 'Create'
      ? { bindingKey: form.value.bindingKey, path: parts.slice(2).join(' '), changeKind: kind, allowedMode: parts[1] ?? null }
      : { bindingKey: form.value.bindingKey, path: parts.slice(1).join(' '), changeKind: kind, allowedMode: null }
  })
}

async function submit(): Promise<void> {
  error.value = null
  try {
    proposal.value = await gov(projectId.value).submit(submitAction.key, {
      code: form.value.code, taskIds: form.value.taskIds, durationHours: Number(form.value.durationHours), scope: scopeEntries(),
      operationPlans: form.value.operations.map((operation) => ({ operation, bindingKey: form.value.bindingKey || null, targetRef: form.value.target || null, gateCodes: [] })),
      extraGates: [],
    })
    submitAction.renew()
    notice.value = `Proposal ${proposal.value.code} submitted. Review the exact digest before approving.`
    acknowledged.value = false
    approveAction = new Action()
    await load()
  } catch (e) {
    fail(e)
  }
}

async function openProposal(id: string): Promise<void> {
  proposal.value = await gov(projectId.value).proposal(id)
  acknowledged.value = false
  approveAction = new Action()
}

async function approve(): Promise<void> {
  if (!proposal.value) return
  error.value = null
  try {
    grant.value = await gov(projectId.value).approve(approveAction.key, proposal.value.id, proposal.value.proposalDigest)
    previewDefaults(grant.value)
    notice.value = 'Approved. A grant record exists; it is a preview authority only and cannot execute anything.'
    await openProposal(proposal.value.id)
    await load()
  } catch (e) {
    fail(e)
    // An altered or stale proposal is never re-approved automatically: reload and review again.
    if (proposal.value) await openProposal(proposal.value.id).catch(() => undefined)
  }
}

async function decide(kind: 'reject' | 'withdraw'): Promise<void> {
  if (!proposal.value) return
  try {
    const g = gov(projectId.value)
    await (kind === 'reject' ? g.reject : g.withdraw)(new Action().key, proposal.value.id, proposal.value.proposalDigest, reason.value)
    notice.value = kind === 'reject' ? 'Proposal rejected.' : 'Proposal withdrawn.'
    reason.value = ''
    await openProposal(proposal.value.id)
    await load()
  } catch (e) {
    fail(e)
  }
}

function previewDefaults(g: GrantDetail): void {
  let taskId = ''
  try {
    taskId = (JSON.parse(g.canonicalDocument) as { tasks?: { id?: string }[] }).tasks?.[0]?.id ?? ''
  } catch {
    taskId = ''
  }
  const plan = g.operationPlans[0]
  preview.value = { taskId, operation: plan?.operation ?? 'LocalImplement', bindingKey: plan?.bindingKey ?? '', targetRef: plan?.targetRef ?? '', inventory: '' }
}

async function openGrant(id: string): Promise<void> {
  try {
    grant.value = await gov(projectId.value).grant(id)
    evaluation.value = null
    exported.value = null
    exportDoc.value = null
    previewDefaults(grant.value)
  } catch (e) {
    fail(e)
  }
}

async function revoke(): Promise<void> {
  if (!grant.value || !window.confirm('Revoke this grant? Revocation is permanent; a new proposal is needed afterwards.')) return
  try {
    grant.value = await gov(projectId.value).revoke(new Action().key, grant.value.id, reason.value || 'Revoked by owner.')
    notice.value = 'Grant revoked.'
    await load()
  } catch (e) {
    fail(e)
  }
}

async function evaluate(): Promise<void> {
  if (!grant.value) return
  try {
    evaluation.value = await gov(projectId.value).evaluate(grant.value.id, {
      taskId: preview.value.taskId, operation: preview.value.operation, bindingKey: preview.value.bindingKey || null, targetRef: preview.value.targetRef || null,
      candidateInventory: preview.value.inventory.trim() ? parseInventory(preview.value.inventory) : null,
      candidateCommitSha: preview.value.inventory.trim() ? '0'.repeat(40) : null, candidateTreeSha: preview.value.inventory.trim() ? '0'.repeat(40) : null,
    })
  } catch (e) {
    fail(e)
  }
}

async function exportAssignment(): Promise<void> {
  if (!grant.value) return
  exported.value = null
  exportDoc.value = null
  exportBanner.value = ''
  try {
    const doc = await gov(projectId.value).assignment(grant.value.id)
    exportBanner.value = doc.banner
    exportDoc.value = doc
    exported.value = JSON.stringify(doc, null, 2)
  } catch (e) {
    fail(e)
  }
}

async function copyMarkdown(): Promise<void> {
  if (!exported.value) return
  error.value = null
  notice.value = null
  try {
    await navigator.clipboard.writeText(toMarkdown(JSON.parse(exported.value), exportBanner.value || PLANNING_BANNER))
    notice.value = 'Copied the complete document as Markdown. It is a planning document, not an authorization.'
  } catch {
    error.value = 'Copying failed; select the complete document below and copy it manually.'
  }
}

watch(projectId, () => { proposal.value = null; grant.value = null; void load() })
onMounted(load)
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Approvals</h1>
        <p class="muted">Human approval of exact, immutable programme proposals. Grants only enable previews: nothing can execute, publish or merge in Phase 2.</p>
      </div>
      <label class="inline-field">Project
        <select v-model="projectId"><option v-for="p in projects" :key="p.id" :value="p.id">{{ p.code }}</option></select>
      </label>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }} <button v-if="reloadable" class="button button--secondary" type="button" @click="load">Reload</button></div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>
    <div v-if="forbidden" class="alert alert--info">Proposal and grant details are visible to the owner and auditors only.</div>

    <section v-if="session.canAdminister && projectId" class="card" aria-labelledby="new-proposal">
      <h2 id="new-proposal">Submit a programme proposal</h2>
      <form @submit.prevent="submit">
        <div class="field-row">
          <label>Code <input v-model="form.code" required maxlength="32" /></label>
          <label>Duration (hours, policy maximum applies) <input v-model.number="form.durationHours" type="number" min="1" max="168" required /></label>
        </div>
        <fieldset>
          <legend>Ready tasks (1–20)</legend>
          <label v-for="t in readyTasks" :key="t.id" class="check"><input v-model="form.taskIds" type="checkbox" :value="t.id" /> {{ t.code }} · {{ t.title }} ({{ t.taskType }})</label>
          <p v-if="!readyTasks.length" class="muted">No Ready tasks.</p>
        </fieldset>
        <label>Repository binding
          <select v-model="form.bindingKey"><option value="">None (planning only)</option><option v-for="k in bindingKeys" :key="k" :value="k">{{ k }}</option></select>
        </label>
        <label>Exact path scope <span class="muted small">one per line: “Modify path”, “Create 100644 path”, “Delete path”</span><textarea v-model="form.scope" rows="4" class="mono"></textarea></label>
        <fieldset>
          <legend>Intended future operations (previews only)</legend>
          <label class="check"><input v-model="form.operations" type="checkbox" value="LocalImplement" /> LocalImplement</label>
          <label class="check"><input v-model="form.operations" type="checkbox" value="LocalVerify" /> LocalVerify</label>
          <label class="check"><input v-model="form.operations" type="checkbox" value="PlanAssignment" /> PlanAssignment</label>
        </fieldset>
        <label>Target ref (work branch) <input v-model="form.target" maxlength="255" /></label>
        <div class="actions"><button class="button" type="submit">Submit proposal</button></div>
      </form>
    </section>

    <h2>Proposals</h2>
    <div v-if="proposals.length" class="table-wrap">
      <table>
        <thead><tr><th scope="col">Code</th><th scope="col">State</th><th scope="col">Tasks</th><th scope="col">Digest</th><th scope="col">Expires</th><th scope="col"><span class="sr-only">Open</span></th></tr></thead>
        <tbody>
          <tr v-for="p in proposals" :key="p.id" :class="{ selected: proposal?.id === p.id }">
            <td class="mono">{{ p.code }}</td>
            <td><span class="badge" :class="p.state === 'Pending' ? 'badge--info' : p.state === 'Approved' ? 'badge--ok' : 'badge--warn'">{{ p.state }}</span></td>
            <td>{{ p.taskCount }}</td><td class="mono">{{ p.proposalDigest.slice(0, 16) }}…</td><td>{{ formatTime(p.expiresAt) }}</td>
            <td><button class="button button--secondary" type="button" @click="openProposal(p.id)">Review<span class="sr-only"> {{ p.code }}</span></button></td>
          </tr>
        </tbody>
      </table>
    </div>
    <p v-else class="muted">No proposals.</p>

    <section v-if="proposal" class="card" aria-labelledby="proposal-heading">
      <h2 id="proposal-heading">Proposal {{ proposal.code }} <span class="badge badge--info">{{ proposal.state }}</span></h2>
      <p>Exact digest to approve:</p>
      <p class="digest mono" aria-label="Proposal digest">{{ proposal.proposalDigest }}</p>
      <p class="muted small">Submitted {{ formatTime(proposal.submittedAt) }} · expires {{ formatTime(proposal.expiresAt) }}</p>
      <div v-if="proposal.driftWarnings.length" class="alert alert--warn" role="alert">Current state differs from the proposal: {{ proposal.driftWarnings.join(', ') }}. It cannot be approved; submit a new proposal.</div>
      <ul class="small"><li v-for="l in proposal.limitations" :key="l">{{ l }}</li></ul>
      <details><summary>Immutable proposal document</summary><pre class="doc">{{ proposal.canonicalDocument }}</pre></details>
      <template v-if="session.canAdminister && proposal.state === 'Pending'">
        <p :class="['small', recent ? 'muted' : 'warn-text']">{{ recent ? 'Session is recent enough to approve.' : 'Approval needs a sign-in (with MFA) within the last 10 minutes. Sign out and sign in again first.' }}</p>
        <label class="check"><input v-model="acknowledged" type="checkbox" /> I reviewed this exact digest, tasks, scope and gates. I understand this records a planning approval and permits no execution.</label>
        <div class="actions">
          <button class="button" type="button" :disabled="!acknowledged" @click="approve">Approve this digest</button>
        </div>
        <label>Reason (reject or withdraw) <input v-model="reason" maxlength="1000" /></label>
        <div class="actions">
          <button class="button button--danger" type="button" :disabled="!reason" @click="decide('reject')">Reject</button>
          <button class="button button--secondary" type="button" :disabled="!reason" @click="decide('withdraw')">Withdraw</button>
        </div>
      </template>
      <p v-if="proposal.decision" class="small">Decision: {{ proposal.decision.decision }} by {{ proposal.decision.decidedBy }} at {{ formatTime(proposal.decision.decidedAt) }} — {{ proposal.decision.reason }}</p>
    </section>

    <h2>Grants</h2>
    <div v-if="grants.length" class="table-wrap">
      <table>
        <thead><tr><th scope="col">Proposal</th><th scope="col">Status</th><th scope="col">Reasons</th><th scope="col">Expires</th><th scope="col"><span class="sr-only">Open</span></th></tr></thead>
        <tbody>
          <tr v-for="g in grants" :key="g.id" :class="{ selected: grant?.id === g.id }">
            <td class="mono">{{ g.proposalCode }}</td>
            <td><span class="badge" :class="g.status === 'Active' ? 'badge--ok' : 'badge--bad'">{{ g.status }}</span></td>
            <td class="small">{{ g.statusReasons.join(', ') || '—' }}</td><td>{{ formatTime(g.expiresAt) }}</td>
            <td><button class="button button--secondary" type="button" @click="openGrant(g.id)">Open<span class="sr-only"> grant for {{ g.proposalCode }}</span></button></td>
          </tr>
        </tbody>
      </table>
    </div>
    <p v-else class="muted">No grants.</p>

    <section v-if="grant" class="card" aria-labelledby="grant-heading">
      <h2 id="grant-heading">Grant for {{ grant.proposalCode }} <span class="badge" :class="grant.status === 'Active' ? 'badge--ok' : 'badge--bad'">{{ grant.status }}</span></h2>
      <p class="alert alert--info">Execution allowed: <strong>no</strong>. This record enables previews only; no publish, merge or remote action exists in Phase 2.</p>
      <p class="small">Grant digest <span class="mono">{{ grant.grantDigest }}</span><br />Proposal digest <span class="mono">{{ grant.proposalDigest }}</span></p>
      <p v-if="grant.statusReasons.length" class="small">Reasons: {{ grant.statusReasons.join(', ') }}</p>
      <h3>Operations (intended, preview only)</h3>
      <ul class="small"><li v-for="o in grant.operationPlans" :key="o.operation + o.targetRef">{{ o.operation }} → <span class="mono">{{ o.targetRef ?? '—' }}</span></li></ul>
      <h3>Exact scope</h3>
      <div class="table-wrap">
        <table>
          <thead><tr><th scope="col">Change</th><th scope="col">Path</th><th scope="col">Expected blob/mode</th><th scope="col">Allowed mode</th></tr></thead>
          <tbody><tr v-for="s in grant.scope" :key="s.bindingKey + s.path"><td>{{ s.changeKind }}</td><td class="mono">{{ s.path }}</td><td class="mono">{{ s.expectedBlob?.slice(0, 12) ?? '—' }} {{ s.expectedMode ?? '' }}</td><td class="mono">{{ s.allowedMode ?? '—' }}</td></tr></tbody>
        </table>
      </div>
      <h3>Gates</h3>
      <ul class="small"><li v-for="gt in grant.gates" :key="gt.operation + gt.code">{{ gt.operation }} · {{ gt.code }} — {{ gt.status }}</li></ul>
      <p v-if="grant.revocation" class="alert alert--warn">{{ grant.revocation.kind }} at {{ formatTime(grant.revocation.revokedAt) }}: {{ grant.revocation.reason }}</p>

      <template v-if="session.canAdminister">
        <h3>Preview an operation</h3>
        <form @submit.prevent="evaluate">
          <div class="field-row">
            <label>Operation <select v-model="preview.operation"><option>PlanAssignment</option><option>LocalImplement</option><option>LocalVerify</option><option>FeaturePublish</option><option>DevelopIntegrate</option></select></label>
            <label>Target ref <input v-model="preview.targetRef" maxlength="255" /></label>
          </div>
          <label>Declared candidate inventory (optional) <textarea v-model="preview.inventory" rows="3" class="mono"></textarea></label>
          <div class="actions"><button class="button button--secondary" type="submit">Preview</button></div>
        </form>
        <div v-if="evaluation" class="alert" :class="evaluation.decision === 'PreviewAllowed' ? 'alert--ok' : 'alert--warn'" role="status">
          <strong>{{ evaluation.decision }}</strong> · execution allowed: no · assurance {{ evaluation.inventoryAssurance }}
          <span v-if="evaluation.reasonCodes.length"> · {{ evaluation.reasonCodes.join(', ') }}</span>
          <ul class="small"><li v-for="d in evaluation.diagnostics" :key="d.code + d.path">{{ d.code }} <span class="mono">{{ d.path ?? '' }}</span></li></ul>
        </div>
        <div class="actions">
          <button class="button button--secondary" type="button" @click="exportAssignment">Planning export</button>
          <button v-if="!grant.revocation" class="button button--danger" type="button" @click="revoke">Revoke grant</button>
        </div>
        <div v-if="exported" class="card export">
          <p :class="['export-banner', exportBanner.startsWith(STALE_BANNER) ? 'export-banner--stale' : '']">{{ exportBanner || PLANNING_BANNER }}</p>
          <p class="small">Export digest <span class="mono" aria-label="Export digest">{{ exportDoc?.exportDigest }}</span> — integrity hash over every other member of this document; not a signature and not an authorization.</p>
          <h4>Approved content (immutable snapshot)</h4>
          <pre class="doc">{{ JSON.stringify(exportDoc?.approved, null, 2) }}</pre>
          <h4>{{ exportDoc?.current?.label ?? 'Current context (not approved)' }}</h4>
          <pre class="doc">{{ JSON.stringify(exportDoc?.current, null, 2) }}</pre>
          <details><summary>Complete document (as copied)</summary><pre class="doc">{{ exported }}</pre></details>
          <button class="button button--secondary" type="button" @click="copyMarkdown">Copy as Markdown</button>
        </div>
      </template>
    </section>
  </div>
</template>
