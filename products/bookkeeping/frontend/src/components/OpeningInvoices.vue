<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import type { Contact } from '../api/types'
import ErrorBanner from './ErrorBanner.vue'
import { useAction } from './useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

interface OpeningInvoiceRow {
  id: number
  invoice_number: string
  invoice_date: string
  due_date: string
  total_cents: number
  status: string
  customer: string
}

const props = defineProps<{ startDate: string }>()
const emit = defineEmits<{ added: [] }>()
const { busy, error, fieldErrors, run } = useAction()
const rows = ref<OpeningInvoiceRow[]>([])
const customers = ref<Contact[]>([])
const form = ref({ contactId: 0, number: '', invoiceDate: '', dueDate: '', amount: '' })

async function load(): Promise<void> {
  rows.value = (await api<{ invoices: OpeningInvoiceRow[] }>('GET', companyPath('/opening-balance/invoices'))).invoices
  const all = (await api<{ contacts: Contact[] }>('GET', companyPath('/contacts'))).contacts
  customers.value = all.filter((c) => c.kind !== 'supplier')
}

onMounted(() => run(load))

async function add(): Promise<void> {
  const body = { ...form.value, dueDate: form.value.dueDate || undefined }
  if (await run(() => api('POST', companyPath('/opening-balance/invoices'), body))) {
    form.value = { contactId: form.value.contactId, number: '', invoiceDate: '', dueDate: '', amount: '' }
    await run(load)
    emit('added')
  }
}
</script>

<template>
  <section class="card">
    <h2>{{ t('openingInvoices') }}</h2>
    <p class="muted">{{ t('openingInvoicesHelp') }}</p>
    <table v-if="rows.length > 0">
      <thead><tr><th>{{ t('number') }}</th><th>{{ t('customer') }}</th><th>{{ t('date') }}</th><th class="num">{{ t('total') }}</th><th>{{ t('status') }}</th></tr></thead>
      <tbody>
        <tr v-for="r in rows" :key="r.id">
          <td>{{ r.invoice_number }}</td><td>{{ r.customer }}</td><td>{{ formatDate(r.invoice_date) }}</td>
          <td class="num">{{ formatCents(r.total_cents) }}</td><td>{{ t(r.status === 'paid' ? 'status_paid' : 'status_issued') }}</td>
        </tr>
      </tbody>
    </table>
    <p v-else class="muted">{{ t('noOpeningInvoices') }}</p>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <form class="form" @submit.prevent="add">
      <label>{{ t('customer') }}
        <select v-model.number="form.contactId">
          <option :value="0" disabled>—</option>
          <option v-for="c in customers" :key="c.id" :value="c.id">{{ c.name }}</option>
        </select>
      </label>
      <label>{{ t('invoiceNumber') }}<input v-model="form.number" placeholder="2026-0042" maxlength="20" /></label>
      <label>{{ t('invoiceDate') }}<input v-model="form.invoiceDate" type="date" :max="props.startDate" /></label>
      <label>{{ t('dueDate') }}<input v-model="form.dueDate" type="date" /></label>
      <label>{{ t('amountInclVat') }}<input v-model="form.amount" inputmode="decimal" placeholder="0,00" /></label>
      <div class="actions"><button class="primary" :disabled="busy">{{ t('addOpeningInvoice') }}</button></div>
    </form>
  </section>
</template>
