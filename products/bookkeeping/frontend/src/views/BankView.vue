<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import { addResult, describeImportError, emptyResult, type ImportResult } from '../bankImport'
import BankLineActions from '../components/BankLineActions.vue'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

interface BankLine {
  id: number; booking_date: string; amount_cents: number; counterparty: string
  description: string; status: 'unmatched' | 'matched' | 'ignored'; invoice_number: string | null
}

const { error, fieldErrors, run } = useAction()
const lines = ref<BankLine[]>([])
const result = ref<ImportResult | null>(null)
const importErrors = ref<string[]>([])
const importing = ref(false)
const invoices = ref([])

async function load(): Promise<void> {
  lines.value = (await api<{ transactions: BankLine[] }>('GET', companyPath('/bank'))).transactions
  invoices.value = (await api<{ invoices: never[] }>('GET', companyPath('/invoices'))).invoices
}

// Imports every chosen file on its own, so one bad file does not stop the others, and keeps the
// outcome on screen. (Before, reloading the list right after the import wiped the error message.)
async function upload(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const files = Array.from(input.files ?? [])
  if (files.length === 0) {
    return
  }
  importing.value = true
  result.value = null
  importErrors.value = []
  result.value = await importFiles(files)
  input.value = ''
  importing.value = false
  await run(load)
}

/** @returns the added-up result, or null when no file could be imported at all */
async function importFiles(files: File[]): Promise<ImportResult | null> {
  let total: ImportResult | null = null
  for (const file of files) {
    try {
      const one = await api<ImportResult>('POST', companyPath('/bank/import'), { xml: await file.text() })
      total = addResult(total ?? emptyResult(), one)
    } catch (e) {
      importErrors.value.push(describeImportError(file.name, e))
    }
  }
  return total
}

function statusText(l: BankLine): string {
  if (l.status === 'ignored') {
    return t('ignored')
  }
  return l.invoice_number ? `${t('paid')} ${l.invoice_number}` : t('booked')
}

onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('bankNav') }}</h1>
      <div class="page__actions">
        <RouterLink to="/bank/insights" class="secondary">{{ t('viewSpending') }}</RouterLink>
        <label class="primary file-button" :class="{ 'is-busy': importing }">
          {{ importing ? t('importing') : t('importStatement') }}
          <input type="file" accept=".xml,.053,.camt,text/xml,application/xml" multiple hidden :disabled="importing" @change="upload" />
        </label>
      </div>
    </header>
    <p class="muted">{{ t('bankHelp') }}</p>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <div v-if="importErrors.length" class="banner banner--error" role="alert">
      <strong>{{ t('importFailed') }}</strong>
      <ul><li v-for="message in importErrors" :key="message">{{ message }}</li></ul>
    </div>
    <div v-if="result" class="banner banner--success" role="status">
      <strong>{{ t('importDone') }}:</strong>
      {{ result.imported }} {{ t('imported') }} · {{ result.matched }} {{ t('matchedAuto') }} · {{ result.duplicates }} {{ t('duplicatesSkipped') }}
      <div v-if="result.imported === 0 && result.duplicates > 0">{{ t('importNothingNew') }}</div>
    </div>
    <table v-if="lines.length" class="table">
      <thead><tr><th>{{ t('date') }}</th><th>{{ t('counterparty') }}</th><th>{{ t('description') }}</th><th class="num">{{ t('amountShort') }}</th><th>{{ t('status') }}</th></tr></thead>
      <tbody>
        <tr v-for="l in lines" :key="l.id">
          <td>{{ formatDate(l.booking_date) }}</td><td>{{ l.counterparty }}</td><td>{{ l.description }}</td>
          <td class="num" :class="{ negative: l.amount_cents < 0 }">{{ formatCents(Number(l.amount_cents)) }}</td>
          <td>
            <BankLineActions v-if="l.status === 'unmatched'" :line-id="l.id" :amount-cents="Number(l.amount_cents)" :invoices="invoices" @done="run(load)" />
            <span v-else class="badge" :class="`badge--${l.status}`">{{ statusText(l) }}</span>
          </td>
        </tr>
      </tbody>
    </table>
    <p v-else class="muted">{{ t('empty') }}</p>
  </section>
</template>
