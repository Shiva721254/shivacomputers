<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api/client'
import type { Contact, DocumentLineInput, InvoiceRow } from '../api/types'
import ErrorBanner from '../components/ErrorBanner.vue'
import LineEditor from '../components/LineEditor.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

const { busy, error, fieldErrors, run } = useAction()
const invoices = ref<InvoiceRow[]>([])
const customers = ref<Contact[]>([])
const showForm = ref(useRoute().query.new === '1')
const today = new Date().toISOString().slice(0, 10)
const emptyLine = (): DocumentLineInput => ({ description: '', amount: '', vatCode: 'sales_21' })
const form = ref({ contactId: 0, invoiceDate: today, supplyDate: today, notes: '', lines: [emptyLine()] })

async function load(): Promise<void> {
  invoices.value = (await api<{ invoices: InvoiceRow[] }>('GET', companyPath('/invoices'))).invoices
  const all = (await api<{ contacts: Contact[] }>('GET', companyPath('/contacts'))).contacts
  customers.value = all.filter((c) => c.kind !== 'supplier')
}

async function issue(): Promise<void> {
  const result = await run(() => api('POST', companyPath('/invoices'), form.value))
  if (result) {
    form.value = { contactId: 0, invoiceDate: today, supplyDate: today, notes: '', lines: [emptyLine()] }
    showForm.value = false
    await run(load)
  }
}

onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('invoices') }}</h1>
      <button v-if="!showForm" class="primary" @click="showForm = true">+ {{ t('newInvoice') }}</button>
    </header>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <form v-if="showForm" class="card form" @submit.prevent="issue">
      <div class="row">
        <label>{{ t('customer') }}
          <select v-model.number="form.contactId" :class="{ invalid: fieldErrors.contactId }" required>
            <option :value="0" disabled>{{ t('choose') }}</option>
            <option v-for="c in customers" :key="c.id" :value="c.id">{{ c.name }}</option>
          </select>
        </label>
        <label>{{ t('invoiceDate') }}<input v-model="form.invoiceDate" type="date" /></label>
        <label>{{ t('supplyDate') }}<input v-model="form.supplyDate" type="date" /></label>
      </div>
      <LineEditor v-model="form.lines" kind="sales" :errors="fieldErrors" />
      <label>{{ t('notes') }}<textarea v-model="form.notes" rows="2" /></label>
      <div class="actions">
        <button class="primary" :disabled="busy">{{ t('issue') }}</button>
        <button type="button" class="link" @click="showForm = false">{{ t('cancel') }}</button>
      </div>
    </form>
    <table v-if="invoices.length" class="table">
      <thead><tr><th>{{ t('number') }}</th><th>{{ t('customer') }}</th><th>{{ t('date') }}</th><th>{{ t('dueDate') }}</th><th class="num">{{ t('total') }}</th><th>{{ t('status') }}</th></tr></thead>
      <tbody>
        <tr v-for="inv in invoices" :key="inv.id">
          <td><RouterLink :to="`/invoices/${inv.id}`">{{ inv.invoice_number }}</RouterLink></td><td>{{ inv.customer }}</td><td>{{ formatDate(inv.invoice_date) }}</td>
          <td>{{ formatDate(inv.due_date) }}</td><td class="num">{{ formatCents(inv.total_cents) }}</td><td><span class="badge" :class="`badge--${inv.status}`">{{ t(`status_${inv.status}`) }}</span><span v-if="inv.sent_at" class="muted"> ✉</span><span v-if="Number(inv.is_opening) === 1" class="muted"> · {{ t('openingInvoiceTag') }}</span></td>
        </tr>
      </tbody>
    </table>
    <p v-else-if="!showForm" class="muted">{{ t('empty') }}</p>
  </section>
</template>
