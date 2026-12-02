<script setup lang="ts">
import QRCode from 'qrcode'
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { t, toggleLanguage } from '../i18n'
import { completeLogin } from '../stores/session'

interface LoginResult { next: 'totp' | 'totp_setup' | 'done'; otpauthUri?: string; secret?: string; csrfToken?: string }

const router = useRouter()
const { busy, error, run } = useAction()
const step = ref<'password' | 'code'>('password')
// The last e-mail used on this browser is filled in again (only the address, never the password).
const LAST_EMAIL_KEY = 'scbms.lastEmail'

function lastEmail(): string {
  try {
    return localStorage.getItem(LAST_EMAIL_KEY) ?? ''
  } catch {
    return ''
  }
}

function rememberEmail(email: string): void {
  try {
    localStorage.setItem(LAST_EMAIL_KEY, email)
  } catch {
    // storage unavailable (private mode): nothing to remember
  }
}

const form = ref({ email: lastEmail(), password: '', code: '', remember: false })
const setup = ref<LoginResult | null>(null)
const qrDataUrl = ref('')

// Readable groups of 4 for typing; authenticator apps ignore the spaces.
function grouped(secret = ''): string {
  return secret.replace(/(.{4})/g, '$1 ').trim()
}

async function submitPassword(): Promise<void> {
  const result = await run(() => api<LoginResult>('POST', '/auth/login', { email: form.value.email, password: form.value.password }))
  if (result) {
    rememberEmail(form.value.email)
  }
  if (result?.next === 'done' && result.csrfToken) {
    await finish(result.csrfToken)   // this computer was remembered: no code needed
    return
  }
  if (result) {
    setup.value = result.next === 'totp_setup' ? result : null
    qrDataUrl.value = setup.value?.otpauthUri ? await QRCode.toDataURL(setup.value.otpauthUri, { margin: 1, width: 200 }) : ''
    step.value = 'code'
  }
}

async function submitCode(): Promise<void> {
  const result = await run(() => api<{ csrfToken: string }>('POST', '/auth/totp', { code: form.value.code, remember: form.value.remember }))
  if (result) {
    await finish(result.csrfToken)
  }
}

async function finish(csrfToken: string): Promise<void> {
  completeLogin(csrfToken)
  await router.push('/companies')
}
</script>

<template>
  <div class="login">
    <form class="card login__card" @submit.prevent="step === 'password' ? submitPassword() : submitCode()">
      <h1>Shiva <span class="muted">{{ t('appName') }}</span></h1>
      <ErrorBanner :message="error" />
      <template v-if="step === 'password'">
        <label>{{ t('email') }}<input v-model="form.email" type="email" autocomplete="username" placeholder="naam@voorbeeld.nl" required :autofocus="form.email === ''" /></label>
        <label>{{ t('password') }}<input v-model="form.password" type="password" autocomplete="current-password" required :autofocus="form.email !== ''" /></label>
      </template>
      <template v-else>
        <div v-if="setup" class="setup">
          <h2>{{ t('setupTitle') }}</h2>
          <p>{{ t('setupText') }}</p>
          <img v-if="qrDataUrl" :src="qrDataUrl" :alt="t('scanQr')" class="qr" />
          <p class="muted">{{ t('orTypeKey') }}</p>
          <p><code class="secret">{{ grouped(setup.secret) }}</code></p>
          <a :href="setup.otpauthUri">{{ t('openInApp') }}</a>
        </div>
        <label>{{ t('code') }}<input v-model="form.code" inputmode="numeric" maxlength="6" autocomplete="one-time-code" required /></label>
        <label class="check"><input v-model="form.remember" type="checkbox" /> {{ t('rememberComputer') }}</label>
      </template>
      <button class="primary" :disabled="busy">{{ step === 'password' ? t('login') : t('verify') }}</button>
      <button type="button" class="link" @click="toggleLanguage">{{ t('language') }}</button>
    </form>
  </div>
</template>
