<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, errorMessage, formatTime, type Project, type Repository } from '../api'
import { useSession } from '../stores/session'

const session = useSession()
const projects = ref<Project[]>([])
const repositories = ref<Repository[]>([])
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const code = ref('')
const name = ref('')
const editing = ref<Project | null>(null)
const editName = ref('')
const editStatus = ref('Active')
const selectedRepository = ref('')

async function load(): Promise<void> {
  try {
    projects.value = (await api.projects()).items
    repositories.value = (await api.repositories()).items
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function create(): Promise<void> {
  error.value = null
  try {
    await api.createProject(code.value, name.value)
    notice.value = `Project ${code.value.toUpperCase()} created.`
    code.value = ''
    name.value = ''
    await load()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

function edit(project: Project): void {
  editing.value = project
  editName.value = project.name
  editStatus.value = project.status
  selectedRepository.value = ''
}

async function save(): Promise<void> {
  if (!editing.value) return
  error.value = null
  try {
    editing.value = await api.updateProject(editing.value.id, editing.value.version, { name: editName.value, status: editStatus.value })
    notice.value = 'Project saved.'
    await load()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function associate(): Promise<void> {
  if (!editing.value || !selectedRepository.value) return
  try {
    await api.associate(editing.value.id, selectedRepository.value)
    notice.value = 'Repository associated.'
    await load()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function dissociate(repository: Repository): Promise<void> {
  if (!editing.value) return
  if (!window.confirm(`Remove ${repository.name} from ${editing.value.code}? Only the internal link is removed; the GitHub repository is not changed.`)) return
  try {
    await api.dissociate(editing.value.id, repository.id)
    notice.value = 'Association removed (internal only).'
    await load()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

onMounted(load)
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Projects</h1>
        <p class="muted">Internal grouping of repositories. Changing a project never changes GitHub.</p>
      </div>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
    <div v-if="notice" class="alert alert--ok" role="status">{{ notice }}</div>

    <section v-if="session.canAdminister" class="card" aria-labelledby="new-project">
      <h2 id="new-project">New project</h2>
      <form @submit.prevent="create">
        <div class="field-row">
          <label>Code <input v-model="code" required maxlength="32" pattern="[A-Za-z][A-Za-z0-9\-]{1,31}" placeholder="WEBSITE" /></label>
          <label>Name <input v-model="name" required maxlength="120" /></label>
        </div>
        <div class="actions"><button class="button" type="submit">Create project</button></div>
      </form>
    </section>

    <h2>All projects</h2>
    <p v-if="!projects.length" class="muted">No projects yet.</p>
    <div v-else class="table-wrap">
      <table>
        <thead><tr><th scope="col">Code</th><th scope="col">Name</th><th scope="col">Status</th><th scope="col">Repositories</th><th scope="col">Updated</th><th scope="col"><span class="sr-only">Actions</span></th></tr></thead>
        <tbody>
          <tr v-for="p in projects" :key="p.id" :class="{ selected: editing?.id === p.id }">
            <td class="mono">{{ p.code }}</td>
            <td>{{ p.name }}</td>
            <td><span class="badge" :class="p.status === 'Active' ? 'badge--ok' : 'badge--warn'">{{ p.status }}</span></td>
            <td>{{ p.repositoryCount }}</td>
            <td>{{ formatTime(p.updatedAt) }}</td>
            <td><button v-if="session.canAdminister" class="button button--secondary" type="button" @click="edit(p)">Manage<span class="sr-only"> {{ p.code }}</span></button></td>
          </tr>
        </tbody>
      </table>
    </div>

    <section v-if="editing" class="card" aria-labelledby="manage-heading">
      <h2 id="manage-heading">Manage {{ editing.code }}</h2>
      <form @submit.prevent="save">
        <div class="field-row">
          <label>Name <input v-model="editName" required maxlength="120" /></label>
          <label>Status
            <select v-model="editStatus"><option>Active</option><option>Paused</option><option>Archived</option></select>
          </label>
        </div>
        <div class="actions"><button class="button" type="submit">Save (version {{ editing.version }})</button></div>
      </form>
      <h2>Repositories</h2>
      <ul>
        <li v-for="r in repositories.filter((x) => x.projectCodes.includes(editing!.code))" :key="r.id">
          {{ r.name }} <button class="button button--danger" type="button" @click="dissociate(r)">Remove link<span class="sr-only"> to {{ r.name }}</span></button>
        </li>
      </ul>
      <form @submit.prevent="associate">
        <label>Associate a repository
          <select v-model="selectedRepository" required>
            <option value="" disabled>Select…</option>
            <option v-for="r in repositories.filter((x) => !x.projectCodes.includes(editing!.code))" :key="r.id" :value="r.id">{{ r.name }}</option>
          </select>
        </label>
        <div class="actions"><button class="button" type="submit">Associate</button></div>
      </form>
    </section>
  </div>
</template>
