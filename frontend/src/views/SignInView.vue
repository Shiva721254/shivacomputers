<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, errorMessage, resetCsrf } from '../api'
import { useSession } from '../stores/session'

const session = useSession()
const router = useRouter()
const route = useRoute()
const step = ref<'password' | 'mfa' | 'recovery'>('password')
const email = ref('')
const password = ref('')
const code = ref('')
const error = ref<string | null>(null)
const busy = ref(false)

async function finish(): Promise<void> {
  resetCsrf()
  await session.refresh()
  const next = typeof route.query.next === 'string' && route.query.next.startsWith('/') ? route.query.next : '/'
  await router.replace(session.needsMfaEnrollment ? '/account' : next)
}

async function submitPassword(): Promise<void> {
  error.value = null
  busy.value = true
  try {
    const result = await api.login(email.value, password.value)
    password.value = ''
    if (result.status === 'mfa_required') step.value = 'mfa'
    else await finish()
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

async function submitCode(): Promise<void> {
  error.value = null
  busy.value = true
  try {
    if (step.value === 'mfa') await api.loginMfa(code.value)
    else await api.loginRecovery(code.value)
    code.value = ''
    await finish()
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <section class="sign-in card" aria-labelledby="sign-in-title">
    <h1 id="sign-in-title">Sign in</h1>
    <p class="muted">Private control plane. Accounts are provisioned by the owner; there is no registration.</p>
    <div v-if="error" class="alert alert--error" role="alert">{{ error }}</div>

    <form v-if="step === 'password'" @submit.prevent="submitPassword">
      <label>Email <input v-model="email" type="email" autocomplete="username" required /></label>
      <label>Password <input v-model="password" type="password" autocomplete="current-password" required /></label>
      <button class="button" type="submit" :disabled="busy">Continue</button>
    </form>

    <form v-else @submit.prevent="submitCode">
      <label v-if="step === 'mfa'">Authenticator code
        <input v-model="code" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9 ]{6,7}" maxlength="7" required />
      </label>
      <label v-else>Recovery code <input v-model="code" autocomplete="off" required /></label>
      <button class="button" type="submit" :disabled="busy">Verify</button>
      <button class="button button--secondary" type="button" @click="step = step === 'mfa' ? 'recovery' : 'mfa'">
        {{ step === 'mfa' ? 'Use a recovery code instead' : 'Use an authenticator code instead' }}
      </button>
    </form>
  </section>
</template>
