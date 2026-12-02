<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { t } from '../i18n'
import { loadCompanies, selectCompany, session } from '../stores/session'

const router = useRouter()
const { busy, error, fieldErrors, run } = useAction()
const showForm = ref(false)
const form = ref({ name: '', address: '', kvkNumber: '', vatNumber: '', filingFrequency: 'quarterly', bookkeepingStart: '2027-01-01' })

onMounted(() => run(loadCompanies))

async function open(id: number): Promise<void> {
  selectCompany(id)
  await router.push('/')
}

async function create(): Promise<void> {
  const result = await run(() => api<{ id: number }>('POST', '/companies', form.value))
  if (result) {
    await loadCompanies()
    await open(result.id)
  }
}
</script>

<template>
  <section class="page page--narrow">
    <h1>{{ t('chooseCompany') }}</h1>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <ul class="list">
      <li v-for="company in session.companies" :key="company.id">
        <button class="list__item" @click="open(company.id)">{{ company.name }}<span class="muted">{{ company.role }}</span></button>
      </li>
    </ul>
    <!-- The form is open by default only for a first company; otherwise it waits behind "+ Add company". -->
    <button v-if="!showForm && session.companies.length > 0" class="secondary" @click="showForm = true">+ {{ t('newCompany') }}</button>
    <form v-if="showForm || session.companies.length === 0" class="card form" @submit.prevent="create">
      <label>{{ t('name') }}<input v-model="form.name" required /></label>
      <label>{{ t('address') }}<input v-model="form.address" /></label>
      <div class="row">
        <label>{{ t('kvk') }}<input v-model="form.kvkNumber" maxlength="8" /></label>
        <label>{{ t('vatNumber') }}<input v-model="form.vatNumber" placeholder="NL000000000B00" /></label>
      </div>
      <div class="row">
        <label>{{ t('filingFrequency') }}
          <select v-model="form.filingFrequency">
            <option value="monthly">{{ t('monthly') }}</option>
            <option value="quarterly">{{ t('quarterly') }}</option>
            <option value="yearly">{{ t('yearly') }}</option>
          </select>
        </label>
        <label>{{ t('startDate') }}<input v-model="form.bookkeepingStart" type="date" required /></label>
      </div>
      <button class="primary" :disabled="busy">{{ t('save') }}</button>
    </form>
  </section>
</template>
