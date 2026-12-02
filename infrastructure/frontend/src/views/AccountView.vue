<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { ApiError, api, errorMessage, formatTime, resetCsrf } from '../api'
import { useSession } from '../stores/session'

const session = useSession()
const router = useRouter()
const setup = ref<{ sharedKey: string; authenticatorUri: string } | null>(null)
const code = ref('')
const recoveryCodes = ref<string[]>([])
const error = ref<string | null>(null)
const busy = ref(false)

async function startSetup(): Promise<void> {
  if (busy.value) return
  error.value = null
  busy.value = true
  try {
    // POST: generating an authenticator key changes security state and is CSRF-protected.
    setup.value = await api.mfaSetup()
  } catch (e) {
    error.value = errorMessage(e)
    if (e instanceof ApiError && e.problem.code === 'mfa_already_enabled') await session.refresh()
  } finally {
    busy.value = false
  }
}

async function enable(): Promise<void> {
  error.value = null
  busy.value = true
  try {
    const result = await api.mfaEnable(code.value)
    recoveryCodes.value = result.recoveryCodes
    setup.value = null
    code.value = ''
    resetCsrf()
    await session.refresh()
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

async function revokeAll(): Promise<void> {
  if (!window.confirm('Sign out every session, including this one?')) return
  await api.revokeSessions()
  session.clear()
  await router.push({ name: 'sign-in' })
}
</script>

<template>
  <div>
    <div class="page-header">
      <div>
        <h1>Account</h1>
        <p class="muted">Session and multi-factor authentication.</p>
        <p v-if="session.isOwner" class="muted small">Independent reviews need a second account with the Auditor role on the project. An operator creates it on the server with <span class="mono">provision-user EMAIL Member</span> and <span class="mono">grant-membership EMAIL PROJECT Auditor</span> (see HOME-SERVER-RUNBOOK.md).</p>
      </div>
    </div>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>
    <div v-if="session.needsMfaEnrollment" class="alert alert--warn" role="status">
      Owner accounts must enrol an authenticator app before any owner operation.
    </div>

    <div class="split">
      <section class="card" aria-labelledby="session-heading">
        <h2 id="session-heading">Session</h2>
        <p><strong>{{ session.me?.email }}</strong></p>
        <p>Roles: <span v-for="role in session.me?.roles" :key="role" class="badge badge--info">{{ role }}</span></p>
        <p class="small muted">Signed in {{ formatTime(session.me?.sessionIssuedAt) }} · ends at the latest {{ formatTime(session.me?.sessionExpiresAt) }}
          (8-hour maximum; 30 minutes of inactivity also signs you out).</p>
        <button class="button button--danger" type="button" @click="revokeAll">Sign out all sessions</button>
      </section>

      <section class="card" aria-labelledby="mfa-heading">
        <h2 id="mfa-heading">Multi-factor authentication</h2>
        <p v-if="session.me?.mfaEnabled"><span class="badge badge--ok">Enabled</span></p>
        <template v-else>
          <p>Status: <span class="badge badge--warn">Not enabled</span></p>
          <button v-if="!setup" class="button" type="button" :disabled="busy" @click="startSetup">Set up authenticator</button>
          <form v-else @submit.prevent="enable">
            <p class="small">Add this key to your authenticator app (time-based, 6 digits), then enter the current code.</p>
            <p class="mono">{{ setup.sharedKey }}</p>
            <label>Verification code <input v-model="code" inputmode="numeric" autocomplete="one-time-code" maxlength="7" required /></label>
            <button class="button" type="submit" :disabled="busy">Enable MFA</button>
          </form>
        </template>
        <div v-if="recoveryCodes.length" class="alert alert--ok" role="status">
          <p><strong>Save these recovery codes now.</strong> Each works once. They will not be shown again.</p>
          <div class="codes mono"><span v-for="c in recoveryCodes" :key="c">{{ c }}</span></div>
        </div>
      </section>
    </div>
  </div>
</template>
