<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { t } from '../i18n'
import { companyPath } from '../stores/session'

const { busy, error, fieldErrors, run } = useAction()
const form = ref({ iban: '', email: '' })
const saved = ref(false)

onMounted(async () => {
  const s = await run(() => api<{ iban: string; email: string }>('GET', companyPath('/settings')))
  if (s) {
    form.value = { iban: s.iban ?? '', email: s.email ?? '' }
  }
})

async function save(): Promise<void> {
  saved.value = false
  saved.value = Boolean(await run(() => api('PUT', companyPath('/settings'), form.value)))
}
</script>

<template>
  <section class="page page--narrow">
    <h1>{{ t('settings') }}</h1>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <form class="card form" @submit.prevent="save">
      <label>{{ t('iban') }}<input v-model="form.iban" placeholder="NL00 BANK 0123 4567 89" /></label>
      <label>{{ t('replyEmail') }}<input v-model="form.email" type="email" /></label>
      <div class="actions">
        <button class="primary" :disabled="busy">{{ t('save') }}</button>
        <span v-if="saved" class="muted">{{ t('saved') }}</span>
      </div>
    </form>
  </section>
</template>
