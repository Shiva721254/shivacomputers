<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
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
interface ImportResult { imported: number; duplicates: number; matched: number }

const { busy, error, fieldErrors, run } = useAction()
const lines = ref<BankLine[]>([])
const result = ref<ImportResult | null>(null)
const invoices = ref([])

async function load(): Promise<void> {
  lines.value = (await api<{ transactions: BankLine[] }>('GET', companyPath('/bank'))).transactions
  invoices.value = (await api<{ invoices: never[] }>('GET', companyPath('/invoices'))).invoices
}

async function upload(event: Event): Promise<void> {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file) {
    return
  }
  result.value = (await run(async () => api<ImportResult>('POST', companyPath('/bank/import'), { xml: await file.text() }))) ?? null
  ;(event.target as HTMLInputElement).value = ''
  await run(load)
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
      <label class="primary file-button">{{ t('importStatement') }}<input type="file" accept=".xml" hidden :disabled="busy" @change="upload" /></label>
    </header>
    <p class="muted">{{ t('bankHelp') }}</p>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <p v-if="result" class="card">
      {{ result.imported }} {{ t('imported') }} · {{ result.matched }} {{ t('matchedAuto') }} · {{ result.duplicates }} {{ t('duplicatesSkipped') }}
    </p>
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
