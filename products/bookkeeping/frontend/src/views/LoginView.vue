<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { t, toggleLanguage } from '../i18n'
import { completeLogin } from '../stores/session'

interface LoginResult { next: 'totp' | 'totp_setup'; otpauthUri?: string; secret?: string }

const router = useRouter()
const { busy, error, run } = useAction()
const step = ref<'password' | 'code'>('password')
const form = ref({ email: '', password: '', code: '' })
const setup = ref<LoginResult | null>(null)

async function submitPassword(): Promise<void> {
  const result = await run(() => api<LoginResult>('POST', '/auth/login', { email: form.value.email, password: form.value.password }))
  if (result) {
    setup.value = result.next === 'totp_setup' ? result : null
    step.value = 'code'
  }
}

async function submitCode(): Promise<void> {
  const result = await run(() => api<{ csrfToken: string }>('POST', '/auth/totp', { code: form.value.code }))
  if (result) {
    completeLogin(result.csrfToken)
    await router.push('/companies')
  }
}
</script>

<template>
  <div class="login">
    <form class="card login__card" @submit.prevent="step === 'password' ? submitPassword() : submitCode()">
      <h1>Shiva <span class="muted">{{ t('appName') }}</span></h1>
      <ErrorBanner :message="error" />
      <template v-if="step === 'password'">
        <label>{{ t('email') }}<input v-model="form.email" type="email" autocomplete="username" required /></label>
        <label>{{ t('password') }}<input v-model="form.password" type="password" autocomplete="current-password" required /></label>
      </template>
      <template v-else>
        <div v-if="setup" class="setup">
          <h2>{{ t('setupTitle') }}</h2>
          <p>{{ t('setupText') }}</p>
          <p>{{ t('secret') }}: <code>{{ setup.secret }}</code></p>
          <a :href="setup.otpauthUri">{{ t('openInApp') }}</a>
        </div>
        <label>{{ t('code') }}<input v-model="form.code" inputmode="numeric" maxlength="6" autocomplete="one-time-code" required /></label>
      </template>
      <button class="primary" :disabled="busy">{{ step === 'password' ? t('login') : t('verify') }}</button>
      <button type="button" class="link" @click="toggleLanguage">{{ t('language') }}</button>
    </form>
  </div>
</template>
