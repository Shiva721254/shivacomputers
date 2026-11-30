<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import type { Contact } from '../api/types'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { t } from '../i18n'
import { companyPath } from '../stores/session'

const { busy, error, fieldErrors, run } = useAction()
const contacts = ref<Contact[]>([])
const showForm = ref(false)
const emptyForm = () => ({ kind: 'customer', name: '', address: '', email: '', vatNumber: '', country: 'NL' })
const form = ref(emptyForm())

async function load(): Promise<void> {
  contacts.value = (await api<{ contacts: Contact[] }>('GET', companyPath('/contacts'))).contacts
}

async function save(): Promise<void> {
  const result = await run(() => api('POST', companyPath('/contacts'), form.value))
  if (result) {
    form.value = emptyForm()
    showForm.value = false
    await run(load)
  }
}

onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('contacts') }}</h1>
      <button v-if="!showForm" class="primary" @click="showForm = true">+ {{ t('newContact') }}</button>
    </header>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <form v-if="showForm" class="card form" @submit.prevent="save">
      <div class="row">
        <label>{{ t('kind') }}
          <select v-model="form.kind">
            <option value="customer">{{ t('customerKind') }}</option>
            <option value="supplier">{{ t('supplierKind') }}</option>
            <option value="both">{{ t('bothKind') }}</option>
          </select>
        </label>
        <label>{{ t('name') }}<input v-model="form.name" required /></label>
      </div>
      <label>{{ t('address') }}<input v-model="form.address" /></label>
      <div class="row">
        <label>{{ t('email') }}<input v-model="form.email" type="email" /></label>
        <label>{{ t('vatNumber') }}<input v-model="form.vatNumber" /></label>
        <label>{{ t('country') }}<input v-model="form.country" maxlength="2" /></label>
      </div>
      <div class="actions">
        <button class="primary" :disabled="busy">{{ t('save') }}</button>
        <button type="button" class="link" @click="showForm = false">{{ t('cancel') }}</button>
      </div>
    </form>
    <table v-if="contacts.length" class="table">
      <thead><tr><th>{{ t('name') }}</th><th>{{ t('kind') }}</th><th>{{ t('vatNumber') }}</th><th>{{ t('country') }}</th></tr></thead>
      <tbody>
        <tr v-for="c in contacts" :key="c.id"><td>{{ c.name }}</td><td>{{ c.kind }}</td><td>{{ c.vatNumber }}</td><td>{{ c.country }}</td></tr>
      </tbody>
    </table>
    <p v-else-if="!showForm" class="muted">{{ t('empty') }}</p>
  </section>
</template>
