<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { formatTime } from '../api'
import {
  Action, candidateContents, gov, governanceMessage, useProjectPicker,
  type Candidate, type Control, type Delivery, type Execution, type GrantDetail, type GrantSummary, type Integration, type PreparedPatch, type Review, type TaskSummary,
} from '../governanceApi'
import { useSession } from '../stores/session'

const session = useSession()
const { projects, projectId, loadProjects } = useProjectPicker()
const executions = ref<Execution[]>([])
const grants = ref<GrantSummary[]>([])
const grant = ref<GrantDetail | null>(null)
const control = ref<Control | null>(null)
const selected = ref<Execution | null>(null)
const candidate = ref<Candidate | null>(null)
const reviews = ref<Review[]>([])
const integration = ref<Integration | null>(null)
const delivery = ref<Delivery | null>(null)
const error = ref<string | null>(null)
const reloadable = ref(false)
const notice = ref<string | null>(null)
const form = ref({ grantId: '', taskId: '', operation: 'LocalImplement', bindingKey: '', targetRef: '' })
const reviewForm = ref({ verdict: 'Accept', notes: '' })
const decisionForm = ref({ outcome: 'Integrate', reason: '', confirmed: false })
const cancelReason = ref('')
const deliveryCancelReason = ref('')
const tasks = ref<TaskSummary[]>([])
const patchTaskId = ref('')
const patchInfo = ref<PreparedPatch | null>(null)
const patchText = ref('')
let requestAction = new Action()
let timer: number | undefined

const ACTIVE = ['Admitted', 'Running']
const anyActive = computed(() => executions.value.some((e) => ACTIVE.includes(e.state)) || (delivery.value !== null && ['Pending', 'Pushed'].includes(delivery.value.state)))
const contents = computed(() => (candidate.value ? candidateContents(candidate.value) : { files: [], checks: [], tests: null }))
const acceptedOnDigest = computed(() => reviews.value.some((r) => r.verdict === 'Accept' && r.candidateDigest === candidate.value?.digest))
const changesRequested = computed(() => reviews.value.some((r) => r.verdict === 'ChangesRequested'))

/** Tasks, bindings and target refs approved in the grant, read from its immutable canonical document. */
const grantPlan = computed(() => {
  if (!grant.value) return { tasks: [] as { id: string; code: string }[], bindings: [] as string[], targets: [] as string[] }
  const doc = JSON.parse(grant.value.canonicalDocument) as { tasks?: { id: string; code: string }[]; bindings?: { bindingKey: string }[] }
  return {
    tasks: (doc.tasks ?? []).map((t) => ({ id: t.id, code: t.code })),
    bindings: (doc.bindings ?? []).map((b) => b.bindingKey),
    targets: [...new Set(grant.value.operationPlans.map((p) => p.targetRef).filter((t): t is string => !!t))],
  }
})

function fail(e: unknown): void {
  const m = governanceMessage(e)
  error.value = m.text
  reloadable.value = m.reload
}

function badge(state: string): string {
  return state === 'CandidateReady' ? 'badge--ok' : state === 'Failed' || state === 'Cancelled' ? 'badge--bad' : 'badge--warn'
}

async function load(): Promise<void> {
  error.value = null
  try {
    if (!projects.value.length) await loadProjects()
    if (!projectId.value) return
    const g = gov(projectId.value)
    control.value = await g.control()
    executions.value = (await g.executions()).items
    grants.value = (await g.grants()).items.filter((x) => x.status === 'Active')
    if (session.canAdminister) tasks.value = (await g.tasks()).items
    if (selected.value) await open(selected.value.id, false)
  } catch (e) {
    fail(e)
  }
}

async function open(id: string, reset = true): Promise<void> {
  const g = gov(projectId.value)
  if (reset) {
    candidate.value = null
    reviews.value = []
    integration.value = null
    delivery.value = null
  }
  selected.value = await g.execution(id)
  if (selected.value.state !== 'CandidateReady') return
  candidate.value = await g.candidate(id)
  reviews.value = await g.reviews(id)
  integration.value = await g.integration(id).catch(() => null)
  delivery.value = integration.value?.outcome === 'Integrate' ? await g.delivery(id).catch(() => null) : null
}

async function pickGrant(): Promise<void> {
  grant.value = form.value.grantId ? await gov(projectId.value).grant(form.value.grantId) : null
  form.value.taskId = grantPlan.value.tasks[0]?.id ?? ''
  form.value.bindingKey = grantPlan.value.bindings[0] ?? ''
  form.value.targetRef = grantPlan.value.targets[0] ?? ''
}

async function requestExecution(): Promise<void> {
  try {
    const { grantId, ...body } = form.value
    const created = await gov(projectId.value).requestExecution(requestAction.key, grantId, body)
    requestAction = new Action()
    notice.value = 'Execution admitted. The runner picks it up shortly; this page refreshes while it is active.'
    await load()
    await open(created.id)
  } catch (e) {
    fail(e)
  }
}

async function pickPatchTask(): Promise<void> {
  patchInfo.value = patchTaskId.value ? await gov(projectId.value).preparedPatch(patchTaskId.value).catch(() => null) : null
}

async function readPatchFile(event: Event): Promise<void> {
  const file = (event.target as HTMLInputElement).files?.[0]
  patchText.value = file ? await file.text() : ''
}

async function uploadPatch(): Promise<void> {
  try {
    patchInfo.value = await gov(projectId.value).uploadPatch(new Action().key, patchTaskId.value, patchText.value)
    notice.value = `Patch stored (SHA-256 ${patchInfo.value.sha256.slice(0, 12)}…). The scripted agent uses the newest upload for this task.`
  } catch (e) {
    fail(e)
  }
}

async function cancel(): Promise<void> {
  if (!selected.value) return
  try {
    await gov(projectId.value).cancelExecution(new Action().key, selected.value.id, cancelReason.value || 'Cancelled by owner')
    notice.value = 'Execution cancelled.'
    await load()
  } catch (e) {
    fail(e)
  }
}

/** Owner retry of a failed delivery: the worker starts again with a fresh attempt budget. */
async function retryDelivery(): Promise<void> {
  if (!selected.value) return
  try {
    delivery.value = await gov(projectId.value).retryDelivery(new Action().key, selected.value.id)
    notice.value = 'Delivery queued again. The worker picks it up within a minute.'
  } catch (e) {
    fail(e)
  }
}

/** Owner cancel of an undelivered delivery. A branch that was already pushed stays on GitHub. */
async function cancelDelivery(): Promise<void> {
  if (!selected.value || !deliveryCancelReason.value.trim()) return
  try {
    delivery.value = await gov(projectId.value).cancelDelivery(new Action().key, selected.value.id, deliveryCancelReason.value.trim())
    notice.value = delivery.value.commitSha ? 'Delivery cancelled. The pushed branch stays on GitHub; delete it there if you no longer need it.' : 'Delivery cancelled.'
  } catch (e) {
    fail(e)
  }
}

async function review(): Promise<void> {
  if (!selected.value || !candidate.value) return
  try {
    await gov(projectId.value).review(new Action().key, selected.value.id,
      { candidateDigest: candidate.value.digest, verdict: reviewForm.value.verdict, notes: reviewForm.value.notes || null })
    notice.value = 'Review recorded (immutable, bound to this digest).'
    await open(selected.value.id, false)
  } catch (e) {
    fail(e)
  }
}

async function decide(): Promise<void> {
  if (!selected.value || !candidate.value || !decisionForm.value.confirmed) return
  try {
    const d = decisionForm.value
    integration.value = await gov(projectId.value).decide(new Action().key, selected.value.id,
      { candidateDigest: candidate.value.digest, outcome: d.outcome, reason: d.reason || null })
    notice.value = d.outcome === 'Integrate' ? 'Integration decided. Download the patch bundle and apply it with git apply.' : 'Candidate rejected.'
  } catch (e) {
    fail(e)
  }
}

async function stopProject(): Promise<void> {
  if (!control.value) return
  try {
    await gov(projectId.value).stop(new Action().key, control.value.version, 'Emergency stop from Executions')
    notice.value = 'Project stopped. Running executions are cancelled within one heartbeat.'
    await load()
  } catch (e) {
    fail(e)
  }
}

function schedule(): void {
  window.clearInterval(timer)
  timer = window.setInterval(() => { if (anyActive.value && !document.hidden) void load() }, 5000)
}

watch(projectId, () => { selected.value = null; void load() })
onMounted(async () => { await load(); schedule() })
onUnmounted(() => window.clearInterval(timer))
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Executions</h1>
        <p class="muted">Admitted work runs the scripted agent in an isolated workspace. A verified candidate needs an independent review before you can integrate it; the result is a patch you apply yourself.</p>
      </div>
      <div class="actions">
        <label class="inline-field">Project
          <select v-model="projectId"><option v-for="p in projects" :key="p.id" :value="p.id">{{ p.code }}</option></select>
        </label>
        <button v-if="session.canAdminister && control && !control.isStopped" class="button button--danger" type="button" @click="stopProject">Emergency stop</button>
        <span v-else-if="control?.isStopped" class="badge badge--bad">Stopped</span>
      </div>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }} <button v-if="reloadable" class="button button--secondary" type="button" @click="load">Reload</button></div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>

    <div class="split">
      <section class="card" aria-labelledby="exec-list">
        <h2 id="exec-list">Executions <span v-if="anyActive" class="badge badge--warn">live</span></h2>
        <div v-if="executions.length" class="table-wrap">
          <table>
            <thead><tr><th scope="col">Requested</th><th scope="col">Operation</th><th scope="col">Target</th><th scope="col">State</th></tr></thead>
            <tbody>
              <tr v-for="e in executions" :key="e.id" :class="{ selected: selected?.id === e.id }">
                <td><button class="link-button" type="button" @click="open(e.id)">{{ formatTime(e.requestedAt) }}</button></td>
                <td>{{ e.operation }}</td><td class="mono small">{{ e.targetRef }}</td>
                <td><span class="badge" :class="badge(e.state)">{{ e.state }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
        <p v-else class="muted">No executions yet.</p>
      </section>

      <section v-if="session.canAdminister" class="card" aria-labelledby="exec-new">
        <h2 id="exec-new">Request an execution</h2>
        <p class="muted small">Needs a sign-in with MFA within the last 10 minutes. The full policy evaluation runs again; only an allowed result is admitted.</p>
        <form @submit.prevent="requestExecution">
          <label>Active grant
            <select v-model="form.grantId" required @change="pickGrant"><option value="" disabled>Select…</option><option v-for="g in grants" :key="g.id" :value="g.id">{{ g.proposalCode }} (until {{ formatTime(g.expiresAt) }})</option></select>
          </label>
          <div class="field-row">
            <label>Task <select v-model="form.taskId" required><option v-for="t in grantPlan.tasks" :key="t.id" :value="t.id">{{ t.code }}</option></select></label>
            <label>Operation <select v-model="form.operation"><option>LocalImplement</option><option>LocalVerify</option></select></label>
          </div>
          <div class="field-row">
            <label>Binding <select v-model="form.bindingKey" required><option v-for="b in grantPlan.bindings" :key="b" :value="b">{{ b }}</option></select></label>
            <label>Target ref <input v-model="form.targetRef" required maxlength="255" /></label>
          </div>
          <div class="actions"><button class="button" type="submit" :disabled="control?.isStopped">Request execution</button></div>
        </form>
      </section>
    </div>

    <section v-if="session.canAdminister" class="card" aria-labelledby="patch-upload">
      <h2 id="patch-upload">Prepared patch</h2>
      <p class="muted small">The scripted agent applies the newest patch uploaded for the task (a unified diff, for example from <span class="mono">git diff</span>, at most about 1 MB). Every upload is kept on record.</p>
      <form class="inline-form" @submit.prevent="uploadPatch">
        <label>Task <select v-model="patchTaskId" required @change="pickPatchTask"><option value="" disabled>Select…</option><option v-for="t in tasks" :key="t.id" :value="t.id">{{ t.code }} — {{ t.title }}</option></select></label>
        <label>Patch file <input type="file" accept=".patch,.diff,text/plain" required @change="readPatchFile" /></label>
        <button class="button button--secondary" type="submit" :disabled="!patchText">Upload</button>
      </form>
      <p v-if="patchInfo" class="small">Current: SHA-256 <span class="mono">{{ patchInfo.sha256.slice(0, 16) }}…</span>, {{ patchInfo.bytes }} bytes, uploaded {{ formatTime(patchInfo.uploadedAt) }}</p>
    </section>

    <section v-if="selected" class="card" aria-labelledby="exec-detail">
      <h2 id="exec-detail">Execution <span class="mono small">{{ selected.id.slice(0, 8) }}</span> <span class="badge" :class="badge(selected.state)">{{ selected.state }}</span></h2>
      <p class="small">{{ selected.operation }} → <span class="mono">{{ selected.targetRef }}</span> · requested {{ formatTime(selected.requestedAt) }}<span v-if="selected.finishedAt"> · finished {{ formatTime(selected.finishedAt) }}</span></p>
      <p v-if="selected.finishReason" class="small">{{ selected.finishReason }}</p>
      <form v-if="session.canAdminister && ACTIVE.includes(selected.state)" class="inline-form" @submit.prevent="cancel">
        <label>Reason <input v-model="cancelReason" maxlength="500" placeholder="Why cancel?" /></label>
        <button class="button button--danger" type="submit">Cancel execution</button>
      </form>

      <template v-if="candidate">
        <h3>Verified candidate</h3>
        <p class="small">Digest <span class="mono">{{ candidate.digest }}</span><br />Baseline <span class="mono">{{ candidate.baselineCommit.slice(0, 12) }}</span> · patch SHA-256 <span class="mono">{{ candidate.patchSha256.slice(0, 16) }}…</span></p>
        <div class="table-wrap">
          <table>
            <thead><tr><th scope="col">File</th><th scope="col">Change</th><th scope="col">Mode</th><th scope="col">SHA-256</th></tr></thead>
            <tbody><tr v-for="f in contents.files" :key="f.path"><td class="mono small">{{ f.path }}</td><td>{{ f.changeKind }}</td><td class="mono small">{{ f.newMode ?? '—' }}</td><td class="mono small">{{ f.sha256?.slice(0, 16) ?? '—' }}</td></tr></tbody>
          </table>
        </div>
        <p class="small">Checks: <span v-for="c in contents.checks" :key="c.command" class="badge" :class="c.exitCode === 0 && !c.timedOut ? 'badge--ok' : 'badge--bad'">{{ c.command }} {{ c.timedOut ? 'timed out' : c.exitCode }}</span></p>
        <p v-if="contents.tests" class="small">Tests: {{ contents.tests.passed }} passed · {{ contents.tests.failed }} failed · {{ contents.tests.skipped }} skipped (of {{ contents.tests.total }})</p>
        <details><summary>Patch</summary><pre class="code-block">{{ candidate.patch }}</pre></details>

        <h3>Reviews</h3>
        <ul class="plain-list small">
          <li v-for="r in reviews" :key="r.id"><span class="badge" :class="r.verdict === 'Accept' ? 'badge--ok' : 'badge--warn'">{{ r.verdict }}</span> {{ formatTime(r.createdAt) }} <span v-if="r.notes">— {{ r.notes }}</span></li>
          <li v-if="!reviews.length" class="muted">No reviews yet. The person who started this execution cannot review it.</li>
        </ul>
        <form v-if="!integration" class="inline-form" @submit.prevent="review">
          <label>Verdict <select v-model="reviewForm.verdict"><option>Accept</option><option value="ChangesRequested">Changes requested</option></select></label>
          <label>Notes <input v-model="reviewForm.notes" maxlength="4000" :required="reviewForm.verdict === 'ChangesRequested'" /></label>
          <button class="button button--secondary" type="submit">Record review</button>
        </form>

        <h3>Owner decision</h3>
        <div v-if="integration">
          <p><span class="badge" :class="integration.outcome === 'Integrate' ? 'badge--ok' : 'badge--bad'">{{ integration.outcome }}</span> {{ formatTime(integration.decidedAt) }} <span v-if="integration.reason">— {{ integration.reason }}</span></p>
          <p v-if="integration.outcome === 'Integrate' && session.canAdminister" class="small">
            <a class="button" :href="gov(projectId).bundleUrl(selected.id)" :download="integration.bundleFileName">Download {{ integration.bundleFileName }}</a><br />
            SHA-256 <span class="mono">{{ integration.bundleSha256 }}</span> — apply with <span class="mono">git apply</span> on your own branch.
          </p>
          <div v-if="delivery" class="small">
            <h3>GitHub delivery</h3>
            <p><span class="badge" :class="delivery.state === 'Delivered' ? 'badge--ok' : ['Failed', 'Cancelled'].includes(delivery.state) ? 'badge--bad' : 'badge--warn'">{{ delivery.state }}</span>
              branch <span class="mono">{{ delivery.targetRef }}</span> → PR into <span class="mono">{{ delivery.baseRef }}</span></p>
            <p v-if="delivery.pullRequestUrl"><a :href="delivery.pullRequestUrl" target="_blank" rel="noopener noreferrer">Pull request #{{ delivery.pullRequestNumber }}</a> — merging is up to you.</p>
            <p v-if="delivery.commitSha">Commit <span class="mono">{{ delivery.commitSha.slice(0, 12) }}</span></p>
            <p v-if="delivery.lastError" class="muted">{{ delivery.lastError }}<span v-if="['Pending', 'Pushed'].includes(delivery.state)"> · next try {{ formatTime(delivery.nextAttemptAt) }}</span></p>
            <p v-if="session.canAdminister && delivery.state === 'Failed'">
              <button class="button button--secondary" type="button" @click="retryDelivery">Retry delivery</button>
            </p>
            <form v-if="session.canAdminister && ['Pending', 'Pushed', 'Failed'].includes(delivery.state)" class="inline-form" @submit.prevent="cancelDelivery">
              <label>Reason <input v-model="deliveryCancelReason" maxlength="400" required placeholder="Why cancel the delivery?" /></label>
              <button class="button button--danger" type="submit">Cancel delivery</button>
            </form>
          </div>
        </div>
        <form v-else-if="session.canAdminister" @submit.prevent="decide">
          <p v-if="!acceptedOnDigest" class="alert alert--warn">Integration needs an independent Accept on this digest first.</p>
          <p v-if="changesRequested" class="alert alert--warn">A reviewer requested changes; only Reject is possible.</p>
          <div class="field-row">
            <label>Decision <select v-model="decisionForm.outcome"><option :disabled="!acceptedOnDigest || changesRequested">Integrate</option><option>Reject</option></select></label>
            <label>Reason <input v-model="decisionForm.reason" maxlength="2000" :required="decisionForm.outcome === 'Reject'" /></label>
          </div>
          <label class="check"><input v-model="decisionForm.confirmed" type="checkbox" /> I reviewed digest <span class="mono">{{ candidate.digest.slice(0, 12) }}</span>; this decision is final.</label>
          <div class="actions"><button class="button" type="submit" :disabled="!decisionForm.confirmed">Record decision</button></div>
        </form>
      </template>
    </section>
  </div>
</template>
