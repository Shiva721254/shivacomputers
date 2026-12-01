<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { language, t } from '../i18n'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

interface Row { code: string; name_nl: string; name_en: string; cents: number }
interface ProfitLoss { revenue: Row[]; expenses: Row[]; revenueCents: number; expenseCents: number; profitCents: number }
interface Balance { date: string; assets: Row[]; liabilities: Row[]; equity: Row[]; assetsCents: number; liabilitiesAndEquityCents: number }
interface IncomeTax {
  profitCents: number; urencriteriumMet: boolean; hoursRequired: number
  ondernemersaftrekCents: number; mkbWinstvrijstellingCents: number; taxableProfitCents: number
}

const { error, run } = useAction()
const year = ref(Math.max(2027, new Date().getFullYear()))
const hours = ref(0)
const starter = ref(false)
const pl = ref<ProfitLoss | null>(null)
const balance = ref<Balance | null>(null)
const tax = ref<IncomeTax | null>(null)

function name(r: Row): string {
  return language.value === 'nl' ? r.name_nl : r.name_en
}

async function downloadJournal(): Promise<void> {
  const data = await run(() => api<{ lines: Record<string, string | number | null>[] }>('GET', `${companyPath('/reports/journal')}?year=${year.value}`))
  if (!data) {
    return
  }
  const header = ['entry_number', 'entry_date', 'description', 'reference', 'account_code', 'debit', 'credit', 'vat_code']
  const rows = data.lines.map((l) => [l.entry_number, l.entry_date, l.description, l.reference, l.account_code,
    (Number(l.debit_cents) / 100).toFixed(2).replace('.', ','), (Number(l.credit_cents) / 100).toFixed(2).replace('.', ','), l.vat_code])
  const csv = [header, ...rows].map((r) => r.map((v) => `"${String(v ?? '').replace(/"/g, '""')}"`).join(';')).join('\r\n')
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob(['\ufeff' + csv], { type: 'text/csv;charset=utf-8' }))
  link.download = `journaal-${year.value}.csv`
  link.click()
}

async function load(): Promise<void> {
  const q = `year=${year.value}`
  pl.value = await api<ProfitLoss>('GET', `${companyPath('/reports/profit-loss')}?${q}`)
  balance.value = await api<Balance>('GET', `${companyPath('/reports/balance-sheet')}?date=${year.value}-12-31`)
  tax.value = await api<IncomeTax>('GET', `${companyPath('/reports/income-tax')}?${q}&hours=${hours.value}&starter=${starter.value ? 1 : 0}`)
}

watch([year, hours, starter], () => run(load))
onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('reports') }}</h1>
      <label class="inline">{{ t('year') }}
        <select v-model.number="year"><option v-for="y in [2026, 2027, 2028]" :key="y" :value="y">{{ y }}</option></select>
      </label>
      <button class="secondary" @click="downloadJournal">{{ t('exportJournal') }}</button>
    </header>
    <ErrorBanner :message="error" />

    <div v-if="pl" class="card">
      <h2>{{ t('profitLoss') }} {{ year }}</h2>
      <table class="table">
        <tbody>
          <tr v-for="r in pl.revenue" :key="r.code"><td>{{ r.code }} {{ name(r) }}</td><td class="num">{{ formatCents(r.cents) }}</td></tr>
          <tr class="strong"><td>{{ t('totalRevenue') }}</td><td class="num">{{ formatCents(pl.revenueCents) }}</td></tr>
          <tr v-for="r in pl.expenses" :key="r.code"><td>{{ r.code }} {{ name(r) }}</td><td class="num">− {{ formatCents(r.cents) }}</td></tr>
          <tr class="strong"><td>{{ t('totalCosts') }}</td><td class="num">− {{ formatCents(pl.expenseCents) }}</td></tr>
          <tr class="strong total-row"><td>{{ t('result') }}</td><td class="num">{{ formatCents(pl.profitCents) }}</td></tr>
        </tbody>
      </table>
    </div>

    <div v-if="balance" class="card">
      <h2>{{ t('balanceSheet') }} {{ formatDate(balance.date) }}</h2>
      <div class="two-col">
        <table class="table">
          <thead><tr><th>{{ t('assets') }}</th><th></th></tr></thead>
          <tbody>
            <tr v-for="r in balance.assets" :key="r.code"><td>{{ name(r) }}</td><td class="num">{{ formatCents(r.cents) }}</td></tr>
            <tr class="strong total-row"><td>{{ t('total') }}</td><td class="num">{{ formatCents(balance.assetsCents) }}</td></tr>
          </tbody>
        </table>
        <table class="table">
          <thead><tr><th>{{ t('liabilitiesEquity') }}</th><th></th></tr></thead>
          <tbody>
            <tr v-for="r in [...balance.liabilities, ...balance.equity]" :key="r.code + r.name_en"><td>{{ name(r) }}</td><td class="num">{{ formatCents(r.cents) }}</td></tr>
            <tr class="strong total-row"><td>{{ t('total') }}</td><td class="num">{{ formatCents(balance.liabilitiesAndEquityCents) }}</td></tr>
          </tbody>
        </table>
      </div>
    </div>

    <div v-if="tax" class="card form">
      <h2>{{ t('incomeTax') }} {{ year }}</h2>
      <div class="row">
        <label>{{ t('hoursWorked') }}<input v-model.number="hours" type="number" min="0" step="1" /></label>
        <label class="check"><input v-model="starter" type="checkbox" /> {{ t('starter') }}</label>
      </div>
      <dl class="totals">
        <dt>{{ t('result') }}</dt><dd>{{ formatCents(tax.profitCents) }}</dd>
        <dt>{{ t('entrepreneurDeduction') }}</dt><dd>− {{ formatCents(tax.ondernemersaftrekCents) }}</dd>
        <dt>{{ t('mkbExemption') }}</dt><dd>− {{ formatCents(tax.mkbWinstvrijstellingCents) }}</dd>
        <dt class="strong">{{ t('taxableProfit') }}</dt><dd class="strong">{{ formatCents(tax.taxableProfitCents) }}</dd>
      </dl>
      <p v-if="!tax.urencriteriumMet" class="muted">{{ t('hoursNotMet') }} ({{ tax.hoursRequired }})</p>
      <p class="muted">{{ t('taxDisclaimer') }}</p>
    </div>
  </section>
</template>
