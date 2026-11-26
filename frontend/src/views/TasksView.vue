<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { api, formatTime, shortSha, type RefObs, type Repository } from '../api'
import { Action, gov, governanceMessage, parseInventory, useProjectPicker, type MilestoneSummary, type Progress, type RequirementSummary, type Task, type TaskSummary } from '../governanceApi'
import { useSession } from '../stores/session'

const session = useSession()
const { projects, projectId, loadProjects } = useProjectPicker()
const tasks = ref<TaskSummary[]>([])
const milestones = ref<MilestoneSummary[]>([])
const requirements = ref<RequirementSummary[]>([])
const progress = ref<Progress | null>(null)
const task = ref<Task | null>(null)
const repositories = ref<Repository[]>([])
const refs = ref<RefObs[]>([])
const installations = ref<{ id: string; accountLogin: string }[]>([])
const error = ref<string | null>(null)
const reloadable = ref(false)
const notice = ref<string | null>(null)
const filterState = ref('')
const form = ref({ milestoneId: '', code: '', title: '', objective: '', taskType: 'Execution' })
const prerequisite = ref('')
const linked = ref<string[]>([])
const binding = ref({ repositoryId: '', installationId: '', ref: '', inventory: '' })
const completion = ref('')
const createAction = new Action()

const project = computed(() => projects.value.find((p) => p.id === projectId.value))
const chosenRef = computed(() => refs.value.find((r) => r.name === binding.value.ref))
const editable = computed(() => task.value?.state === 'Draft')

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
    const [t, m, p] = await Promise.all([g.tasks({ state: filterState.value || undefined }), g.milestones(), g.progress()])
    tasks.value = t.items
    milestones.value = m.items
    progress.value = p
    requirements.value = (await Promise.all(m.items.map((x) => g.requirements(x.id)))).flatMap((x) => x.items)
    if (task.value) await open(task.value.id)
    if (session.canAdminister && !repositories.value.length) {
      repositories.value = (await api.repositories()).items.filter((r) => project.value && r.projectCodes.includes(project.value.code))
      installations.value = (await api.installations()).map((i) => ({ id: i.id, accountLogin: i.accountLogin }))
    }
  } catch (e) {
    fail(e)
  }
}

async function open(id: string): Promise<void> {
  task.value = await gov(projectId.value).task(id)
  linked.value = [...task.value.requirementRevisionIds]
}

async function run(label: string, fn: () => Promise<Task>): Promise<void> {
  error.value = null
  try {
    task.value = await fn()
    linked.value = [...task.value.requirementRevisionIds]
    notice.value = label
    await load()
  } catch (e) {
    fail(e)
  }
}

async function create(): Promise<void> {
  await run('Task registered as Draft.', async () => {
    const t = await gov(projectId.value).createTask(createAction.key, form.value)
    createAction.renew()
    form.value = { ...form.value, code: '', title: '', objective: '' }
    return t
  })
}

const t = () => task.value!
const setState = (state: string, extra: Record<string, string> = {}) =>
  run(`Task is now ${state}.`, () => gov(projectId.value).updateTask(new Action().key, t().id, t().version, { state, ...extra }))
const addDependency = () => run('Dependency added.', () => gov(projectId.value).addDependency(new Action().key, t().id, t().version, prerequisite.value))
const removeDependency = (id: string) => run('Dependency removed.', () => gov(projectId.value).removeDependency(new Action().key, t().id, t().version, id))
const saveLinks = () => run('Requirement links saved.', () => gov(projectId.value).linkRequirements(new Action().key, t().id, t().version, linked.value))

async function pickRepository(): Promise<void> {
  refs.value = binding.value.repositoryId ? await api.refs(binding.value.repositoryId) : []
  binding.value.ref = refs.value.find((r) => r.treeSha)?.name ?? ''
}

const saveBinding = () => run('Repository baseline bound. The inventory is your declaration and is not independently verified.', () =>
  gov(projectId.value).bindRepositories(new Action().key, t().id, t().version, [{
    repositoryId: binding.value.repositoryId, installationId: binding.value.installationId, baselineRef: binding.value.ref,
    commitSha: chosenRef.value?.commitSha ?? '', treeSha: chosenRef.value?.treeSha ?? '', inventory: parseInventory(binding.value.inventory),
  }]))

watch(projectId, () => { task.value = null; repositories.value = []; void load() })
watch(filterState, () => void load())
onMounted(load)
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Tasks</h1>
        <p class="muted">Planning and execution tasks. Execution work cannot be accepted in Phase 2.</p>
      </div>
      <label class="inline-field">Project
        <select v-model="projectId"><option v-for="p in projects" :key="p.id" :value="p.id">{{ p.code }}</option></select>
      </label>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }} <button v-if="reloadable" class="button button--secondary" type="button" @click="load">Reload</button></div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>

    <div v-if="progress" class="grid" role="list" aria-label="Progress">
      <div class="card" role="listitem"><div class="muted small">Planning complete</div><div class="stat">{{ progress.tasks.planningComplete }} / {{ progress.tasks.planningTotal }}</div><span class="muted small">cancelled excluded</span></div>
      <div class="card" role="listitem"><div class="muted small">Execution tasks</div><div class="stat">{{ progress.tasks.executionTotal }}</div><span class="muted small">acceptance {{ progress.executionAcceptance }}</span></div>
      <div class="card" role="listitem"><div class="muted small">Blocked</div><div class="stat">{{ progress.tasks.blocked }}</div></div>
      <div class="card" role="listitem"><div class="muted small">Active grants (preview only)</div><div class="stat">{{ progress.activeGrantCount }}</div><span v-if="progress.redacted" class="muted small">details hidden for your role</span></div>
    </div>

    <section v-if="session.canAdminister && projectId" class="card" aria-labelledby="new-task">
      <h2 id="new-task">Register a task</h2>
      <form @submit.prevent="create">
        <div class="field-row">
          <label>Milestone
            <select v-model="form.milestoneId" required><option value="" disabled>Select…</option><option v-for="m in milestones.filter((x) => x.state === 'Draft' || x.state === 'Active')" :key="m.id" :value="m.id">{{ m.code }}</option></select>
          </label>
          <label>Code <input v-model="form.code" required maxlength="32" /></label>
          <label>Type <select v-model="form.taskType"><option>Execution</option><option>Planning</option></select></label>
        </div>
        <label>Title <input v-model="form.title" required maxlength="160" /></label>
        <label>Objective <textarea v-model="form.objective" required rows="3"></textarea></label>
        <div class="actions"><button class="button" type="submit">Register task</button></div>
      </form>
    </section>

    <h2>Tasks</h2>
    <label class="inline-field">Filter by state
      <select v-model="filterState"><option value="">All</option><option>Draft</option><option>Ready</option><option>Blocked</option><option>PlanningComplete</option><option>Cancelled</option></select>
    </label>
    <p v-if="!tasks.length" class="muted">No tasks.</p>
    <div v-else class="table-wrap">
      <table>
        <thead><tr><th scope="col">Code</th><th scope="col">Title</th><th scope="col">Type</th><th scope="col">State</th><th scope="col">Updated</th><th scope="col"><span class="sr-only">Open</span></th></tr></thead>
        <tbody>
          <tr v-for="x in tasks" :key="x.id" :class="{ selected: task?.id === x.id }">
            <td class="mono">{{ x.code }}</td><td>{{ x.title }}</td><td>{{ x.taskType }}</td>
            <td><span class="badge" :class="x.state === 'Ready' ? 'badge--ok' : x.state === 'Blocked' ? 'badge--bad' : 'badge--info'">{{ x.state }}</span></td>
            <td>{{ formatTime(x.updatedAt) }}</td>
            <td><button class="button button--secondary" type="button" @click="open(x.id)">Open<span class="sr-only"> {{ x.code }}</span></button></td>
          </tr>
        </tbody>
      </table>
    </div>

    <section v-if="task" class="card" aria-labelledby="task-heading">
      <h2 id="task-heading">{{ task.code }} · {{ task.title }} <span class="badge badge--info">version {{ task.version }}</span></h2>
      <p class="prewrap">{{ task.objective }}</p>
      <p v-if="task.blocker" class="alert alert--warn">Blocked: {{ task.blocker }}</p>
      <div v-if="session.canAdminister" class="actions">
        <button v-if="task.state === 'Draft'" class="button" type="button" @click="setState('Ready')">Mark ready</button>
        <button v-if="task.state === 'Ready'" class="button button--secondary" type="button" @click="setState('Blocked', { blocker: 'Blocked by owner' })">Mark blocked</button>
        <button v-if="task.state === 'Blocked'" class="button button--secondary" type="button" @click="setState('Ready')">Unblock</button>
        <button v-if="task.state === 'Ready' || task.state === 'Blocked'" class="button button--secondary" type="button" @click="setState('Draft')">Back to draft</button>
        <button v-if="task.state !== 'Cancelled' && task.state !== 'PlanningComplete'" class="button button--danger" type="button" @click="setState('Cancelled')">Cancel task</button>
      </div>
      <form v-if="session.canAdminister && task.taskType === 'Planning' && task.state === 'Ready'" @submit.prevent="setState('PlanningComplete', { completionReference: completion })">
        <label>Completion reference (document path or record) <input v-model="completion" required maxlength="300" /></label>
        <div class="actions"><button class="button" type="submit">Complete planning task</button></div>
      </form>

      <h3>Dependencies</h3>
      <ul class="plain-list">
        <li v-for="d in task.dependencyIds" :key="d">{{ tasks.find((x) => x.id === d)?.code ?? d }}
          <button v-if="session.canAdminister && editable" class="button button--danger" type="button" @click="removeDependency(d)">Remove</button>
        </li>
      </ul>
      <form v-if="session.canAdminister && editable" class="inline-form" @submit.prevent="addDependency">
        <label>Prerequisite <select v-model="prerequisite" required><option value="" disabled>Select…</option><option v-for="x in tasks.filter((y) => y.id !== task!.id)" :key="x.id" :value="x.id">{{ x.code }}</option></select></label>
        <button class="button button--secondary" type="submit">Add dependency</button>
      </form>

      <h3>Requirement revisions</h3>
      <fieldset :disabled="!session.canAdminister || !editable">
        <legend class="sr-only">Linked requirement revisions</legend>
        <label v-for="r in requirements" :key="r.latestRevisionId" class="check"><input v-model="linked" type="checkbox" :value="r.latestRevisionId" /> {{ r.code }} (revision {{ r.latestRevision }})</label>
      </fieldset>
      <div v-if="session.canAdminister && editable" class="actions"><button class="button button--secondary" type="button" @click="saveLinks">Save links</button></div>

      <h3>Repository baseline</h3>
      <p v-if="task.repositoryBindings === null" class="muted">Binding details are visible to the owner and auditors.</p>
      <ul v-else class="plain-list">
        <li v-for="b in task.repositoryBindings" :key="b.id">
          <span class="mono">{{ b.refName }}</span> commit <span class="mono">{{ shortSha(b.commitSha) }}</span> tree <span class="mono">{{ shortSha(b.treeSha) }}</span>
          · {{ b.inventoryCount }} declared paths <span class="badge badge--synthetic">{{ b.providerMode }}</span> <span class="badge badge--warn">declared, not verified</span>
        </li>
      </ul>
      <form v-if="session.canAdminister && editable" @submit.prevent="saveBinding">
        <div class="field-row">
          <label>Repository <select v-model="binding.repositoryId" required @change="pickRepository"><option value="" disabled>Select…</option><option v-for="r in repositories" :key="r.id" :value="r.id">{{ r.name }}</option></select></label>
          <label>Installation <select v-model="binding.installationId" required><option value="" disabled>Select…</option><option v-for="i in installations" :key="i.id" :value="i.id">{{ i.accountLogin }}</option></select></label>
          <label>Baseline ref <select v-model="binding.ref" required><option v-for="r in refs" :key="r.name" :value="r.name" :disabled="!r.treeSha">{{ r.name }}{{ r.treeSha ? '' : ' (no tree observed)' }}</option></select></label>
        </div>
        <p v-if="chosenRef" class="muted small">Observed commit <span class="mono">{{ chosenRef.commitSha }}</span>, tree <span class="mono">{{ chosenRef.treeSha }}</span> at {{ formatTime(chosenRef.observedAt) }}</p>
        <label>Declared inventory <span class="muted small">one per line: “100644 &lt;40-hex blob&gt; path”</span><textarea v-model="binding.inventory" required rows="4" class="mono"></textarea></label>
        <div class="actions"><button class="button" type="submit">Bind baseline</button></div>
      </form>
    </section>
  </div>
</template>
