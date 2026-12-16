<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import { useSession } from './stores/session'
import { Action, globalControl, governanceMessage } from './governanceApi'
import { api } from './api'
import { providerBanner } from './providerBanner'

const session = useSession()
const route = useRoute()
const router = useRouter()
const menuOpen = ref(false)
const signedIn = computed(() => session.me !== null && !route.meta.public)

const links = [
  { to: '/', label: 'Overview' },
  { to: '/projects', label: 'Projects' },
  { to: '/repositories', label: 'Repositories' },
  { to: '/synchronization', label: 'Synchronization' },
  { to: '/milestones', label: 'Milestones' },
  { to: '/tasks', label: 'Tasks' },
  { to: '/approvals', label: 'Approvals' },
  { to: '/executions', label: 'Executions' },
  { to: '/governance', label: 'Governance' },
  { to: '/knowledge', label: 'Knowledge' },
  { to: '/audit', label: 'Audit' },
  { to: '/system', label: 'System' },
  { to: '/account', label: 'Account' },
]

watch(() => route.fullPath, () => { menuOpen.value = false })

const providerMode = ref<string | null>(null)
const banner = computed(() => providerBanner(providerMode.value))

/** The health endpoint needs a session, so the mode is known only after sign-in; until then the synthetic text stays. */
watch(signedIn, async (now) => {
  if (!now) return
  try {
    providerMode.value = (await api.health()).providerMode
  } catch {
    providerMode.value = null
  }
}, { immediate: true })

const stopMessage = ref<string | null>(null)

/** Always-visible global emergency stop for the owner (MFA). Stops every project; running executions are cancelled. */
async function stopEverything(): Promise<void> {
  if (!window.confirm('Stop ALL governance and executions now?')) return
  try {
    const control = await globalControl.get()
    if (control.isStopped) {
      stopMessage.value = 'Already stopped.'
      return
    }
    await globalControl.stop(new Action().key, control.version, 'Global emergency stop')
    stopMessage.value = 'Everything is stopped. Resume from Governance.'
  } catch (e) {
    stopMessage.value = governanceMessage(e).text
  }
}

async function signOut(): Promise<void> {
  await session.signOut()
  await router.push({ name: 'sign-in' })
}
</script>

<template>
  <a class="skip-link" href="#main">Skip to content</a>
  <div class="synthetic-banner" role="note">
    <strong>{{ banner.title }}</strong> — {{ banner.text }}
  </div>
  <div :class="['shell', { 'shell--public': !signedIn }]">
    <header v-if="signedIn" class="topbar">
      <span class="brand">Shiva DevOps Manager</span>
      <button class="menu-toggle" type="button" :aria-expanded="menuOpen" aria-controls="primary-nav" @click="menuOpen = !menuOpen">
        Menu
      </button>
    </header>
    <nav v-if="signedIn" id="primary-nav" :class="['sidebar', { open: menuOpen }]" aria-label="Primary">
      <span class="brand brand--sidebar">Shiva DevOps Manager</span>
      <ul>
        <li v-for="link in links" :key="link.to">
          <RouterLink :to="link.to" active-class="" exact-active-class="active">{{ link.label }}</RouterLink>
        </li>
      </ul>
      <div class="sidebar-footer">
        <span class="muted small">{{ session.me?.email }}</span>
        <span v-if="session.isOwner" class="badge" :class="session.canAdminister ? 'badge--ok' : 'badge--warn'">
          {{ session.canAdminister ? 'Owner · MFA' : 'Owner · MFA needed' }}
        </span>
        <button v-if="session.canAdminister" type="button" class="button button--danger" @click="stopEverything">Emergency stop</button>
        <span v-if="stopMessage" class="small" role="status">{{ stopMessage }}</span>
        <button type="button" class="button button--ghost" @click="signOut">Sign out</button>
      </div>
    </nav>
    <main id="main" tabindex="-1" class="content">
      <RouterView />
    </main>
  </div>
</template>
