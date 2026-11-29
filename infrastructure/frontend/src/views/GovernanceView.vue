<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { formatTime } from '../api'
import { Action, globalControl, gov, governanceMessage, useProjectPicker, type Control, type PolicyAssignment, type PolicyRevision } from '../governanceApi'
import { useSession } from '../stores/session'

const session = useSession()
const { projects, projectId, loadProjects } = useProjectPicker()
const project = ref<Control | null>(null)
const global = ref<Control | null>(null)
const policies = ref<PolicyRevision[]>([])
const assignments = ref<PolicyAssignment[]>([])
const error = ref<string | null>(null)
const reloadable = ref(false)
const notice = ref<string | null>(null)
const reason = ref('')
const ack = ref(false)
const policy = ref({ code: '', operations: ['LocalImplement', 'LocalVerify'] as string[], prefixes: 'feature/', protectedPaths: '', maxGrantHours: 48, maxScopeEntries: 100, requireIndependentReview: true })
const assignPolicyId = ref('')

function fail(e: unknown): void {
  const m = governanceMessage(e)
  error.value = m.text
  reloadable.value = m.reload
}

async function load(): Promise<void> {
  error.value = null
  try {
    if (!projects.value.length) await loadProjects()
    if (session.canAdminister) global.value = await globalControl.get()
    if (!projectId.value) return
    const g = gov(projectId.value)
    project.value = await g.control()
    policies.value = (await g.policies()).items
    assignments.value = (await g.assignments()).items
  } catch (e) {
    fail(e)
  }
}

async function setControl(scope: 'project' | 'global', stop: boolean): Promise<void> {
  const target = scope === 'project' ? project.value : global.value
  if (!target) return
  if (!stop && !ack.value) {
    error.value = 'Confirm the acknowledgement before resuming.'
    return
  }

  try {
    const g = gov(projectId.value)
    const key = new Action().key
    const result = scope === 'project'
      ? await (stop ? g.stop(key, target.version, reason.value || 'Emergency stop') : g.resume(key, target.version, reason.value))
      : await (stop ? globalControl.stop(key, target.version, reason.value || 'Emergency stop') : globalControl.resume(key, target.version, reason.value))
    notice.value = stop ? `${scope === 'project' ? 'Project' : 'Global'} governance stopped.` : `Resumed with a new epoch (${result.epoch}); earlier grants stay invalid.`
    ack.value = false
    await load()
  } catch (e) {
    fail(e)
  }
}

async function createPolicy(): Promise<void> {
  const latest = policies.value.filter((p) => p.code === policy.value.code.toUpperCase()).reduce((n, p) => Math.max(n, p.revision), 0)
  try {
    await gov(projectId.value).createPolicy(new Action().key, {
      code: policy.value.code, expectedLatestRevision: latest,
      profile: {
        allowedOperations: policy.value.operations, allowedRefPrefixes: policy.value.prefixes.split(/\s+/).filter(Boolean),
        protectedPaths: policy.value.protectedPaths.split(/\s+/).filter(Boolean), maxGrantHours: Number(policy.value.maxGrantHours),
        maxScopeEntries: Number(policy.value.maxScopeEntries), requireIndependentReview: policy.value.requireIndependentReview,
      },
    })
    notice.value = 'Policy revision recorded (immutable). Assign it to make it active.'
    await load()
  } catch (e) {
    fail(e)
  }
}

async function assign(): Promise<void> {
  const current = assignments.value.filter((a) => a.scopeKey === 'project').reduce((n, a) => Math.max(n, Number(a.sequence)), 0)
  try {
    await gov(projectId.value).assign(new Action().key, { repositoryId: null, policyId: assignPolicyId.value, expectedSequence: current })
    notice.value = 'Policy assigned. Existing grants under the previous policy are invalidated.'
    await load()
  } catch (e) {
    fail(e)
  }
}

watch(projectId, () => void load())
onMounted(load)
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Governance</h1>
        <p class="muted">Emergency stop and policy revisions. Stop is immediate; resume needs a recent MFA sign-in and starts a new epoch.</p>
      </div>
      <label class="inline-field">Project
        <select v-model="projectId"><option v-for="p in projects" :key="p.id" :value="p.id">{{ p.code }}</option></select>
      </label>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }} <button v-if="reloadable" class="button button--secondary" type="button" @click="load">Reload</button></div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>

    <div class="split">
      <section v-if="project" class="card" aria-labelledby="project-control">
        <h2 id="project-control">Project control</h2>
        <p><span class="badge" :class="project.isStopped ? 'badge--bad' : 'badge--ok'">{{ project.isStopped ? 'Stopped' : 'Running' }}</span> epoch {{ project.epoch }} · {{ project.reason }} · {{ formatTime(project.changedAt) }}</p>
        <p v-if="project.globalIsStopped" class="alert alert--warn">Global governance is stopped.</p>
        <div v-if="session.canAdminister" class="actions">
          <button v-if="!project.isStopped" class="button button--danger" type="button" @click="setControl('project', true)">Stop project governance</button>
          <button v-else class="button" type="button" @click="setControl('project', false)">Resume project</button>
        </div>
      </section>
      <section v-if="global" class="card" aria-labelledby="global-control">
        <h2 id="global-control">Global control</h2>
        <p><span class="badge" :class="global.isStopped ? 'badge--bad' : 'badge--ok'">{{ global.isStopped ? 'Stopped' : 'Running' }}</span> epoch {{ global.epoch }} · {{ global.reason }}</p>
        <div class="actions">
          <button v-if="!global.isStopped" class="button button--danger" type="button" @click="setControl('global', true)">Stop all governance</button>
          <button v-else class="button" type="button" @click="setControl('global', false)">Resume all</button>
        </div>
      </section>
    </div>
    <div v-if="session.canAdminister" class="card">
      <label>Reason <input v-model="reason" maxlength="1000" placeholder="Why are you stopping or resuming?" /></label>
      <label class="check"><input v-model="ack" type="checkbox" /> Resuming starts a new epoch; grants from before the stop stay invalid and need new proposals.</label>
    </div>

    <h2>Policy revisions</h2>
    <div v-if="policies.length" class="table-wrap">
      <table>
        <thead><tr><th scope="col">Code</th><th scope="col">Revision</th><th scope="col">Operations</th><th scope="col">Refs</th><th scope="col">Max hours</th><th scope="col">Review</th><th scope="col">Digest</th></tr></thead>
        <tbody><tr v-for="p in policies" :key="p.id"><td class="mono">{{ p.code }}</td><td>{{ p.revision }}</td><td class="small">{{ p.profile.allowedOperations.join(', ') }}</td><td class="mono small">{{ p.profile.allowedRefPrefixes.join(' ') }}</td><td>{{ p.profile.maxGrantHours }}</td><td>{{ p.profile.requireIndependentReview ? 'required' : '—' }}</td><td class="mono small">{{ p.profileDigest.slice(0, 12) }}</td></tr></tbody>
      </table>
    </div>
    <p v-else class="muted">Built-in default policy only (local operations, feature/ and remediation/ refs, 168 hours).</p>
    <h3>Assignments</h3>
    <ul class="plain-list small"><li v-for="a in assignments" :key="a.id">{{ a.scopeKey }} #{{ a.sequence }} → {{ a.policyCode }} r{{ a.policyRevision }} <span v-if="a.active" class="badge badge--ok">active</span></li></ul>

    <section v-if="session.canAdminister && projectId" class="card" aria-labelledby="new-policy">
      <h2 id="new-policy">New policy revision</h2>
      <form @submit.prevent="createPolicy">
        <div class="field-row">
          <label>Code <input v-model="policy.code" required maxlength="32" /></label>
          <label>Max grant hours <input v-model.number="policy.maxGrantHours" type="number" min="1" max="168" required /></label>
          <label>Max scope entries <input v-model.number="policy.maxScopeEntries" type="number" min="1" max="500" required /></label>
        </div>
        <fieldset><legend>Allowed operations</legend>
          <label v-for="o in ['PlanAssignment', 'LocalImplement', 'LocalVerify']" :key="o" class="check"><input v-model="policy.operations" type="checkbox" :value="o" /> {{ o }}</label>
        </fieldset>
        <label>Allowed ref prefixes <input v-model="policy.prefixes" /></label>
        <label>Additional protected paths (space separated) <input v-model="policy.protectedPaths" /></label>
        <label class="check"><input v-model="policy.requireIndependentReview" type="checkbox" /> Require independent review for LocalVerify</label>
        <div class="actions"><button class="button" type="submit">Record revision</button></div>
      </form>
      <form class="inline-form" @submit.prevent="assign">
        <label>Assign to project <select v-model="assignPolicyId" required><option value="" disabled>Select…</option><option v-for="p in policies" :key="p.id" :value="p.id">{{ p.code }} r{{ p.revision }}</option></select></label>
        <button class="button button--secondary" type="submit">Assign</button>
      </form>
    </section>
  </div>
</template>
