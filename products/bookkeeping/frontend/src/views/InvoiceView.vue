<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { vatCodeLabel } from '../i18n/vatCodes'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

interface Line { line_no: number; description: string; net_cents: number; vat_code: string; vat_cents: number }
interface Detail {
  invoice: Record<string, string | number> & { lines: Line[] }
  seller: { name: string; address: string; kvkNumber: string; vatNumber: string }
}

const route = useRoute()
const { error, run } = useAction()
const data = ref<Detail | null>(null)
const netCents = computed(() => (data.value?.invoice.lines ?? []).reduce((sum, l) => sum + Number(l.net_cents), 0))
const vatTotal = computed(() => (data.value?.invoice.lines ?? []).reduce((sum, l) => sum + Number(l.vat_cents), 0))

onMounted(async () => {
  data.value = (await run(() => api<Detail>('GET', companyPath(`/invoices/${route.params.id}`)))) ?? null
})

function print(): void {
  window.print()
}
</script>

<template>
  <section class="page">
    <header class="page__header no-print">
      <RouterLink to="/invoices" class="link">← {{ t('invoices') }}</RouterLink>
      <button class="primary" @click="print">{{ t('printPdf') }}</button>
    </header>
    <ErrorBanner :message="error" />
    <article v-if="data" class="card invoice-doc">
      <header class="invoice-doc__head">
        <div>
          <h2>{{ data.seller.name }}</h2>
          <p>{{ data.seller.address }}</p>
          <p>{{ t('kvkShort') }} {{ data.seller.kvkNumber }} · {{ t('vatShort') }} {{ data.seller.vatNumber }}</p>
        </div>
        <h1>{{ t('invoiceTitle') }}</h1>
      </header>
      <div class="invoice-doc__meta">
        <div>
          <strong>{{ data.invoice.customer_name }}</strong>
          <p>{{ data.invoice.customer_address }}</p>
          <p v-if="data.invoice.customer_vat_number">{{ t('vatShort') }} {{ data.invoice.customer_vat_number }}</p>
        </div>
        <dl>
          <dt>{{ t('number') }}</dt><dd>{{ data.invoice.invoice_number }}</dd>
          <dt>{{ t('invoiceDate') }}</dt><dd>{{ formatDate(String(data.invoice.invoice_date)) }}</dd>
          <dt>{{ t('supplyDate') }}</dt><dd>{{ formatDate(String(data.invoice.supply_date)) }}</dd>
          <dt>{{ t('dueDate') }}</dt><dd>{{ formatDate(String(data.invoice.due_date)) }}</dd>
        </dl>
      </div>
      <table class="table">
        <thead><tr><th>{{ t('description') }}</th><th>{{ t('vatCode') }}</th><th class="num">{{ t('amount') }}</th></tr></thead>
        <tbody>
          <tr v-for="l in data.invoice.lines" :key="l.line_no">
            <td>{{ l.description }}</td><td>{{ vatCodeLabel(l.vat_code) }}</td><td class="num">{{ formatCents(Number(l.net_cents)) }}</td>
          </tr>
        </tbody>
      </table>
      <dl class="totals">
        <dt>{{ t('subtotal') }}</dt><dd>{{ formatCents(netCents) }}</dd>
        <dt>{{ t('vatAmount') }}</dt><dd>{{ formatCents(vatTotal) }}</dd>
        <dt class="strong">{{ t('total') }}</dt><dd class="strong">{{ formatCents(Number(data.invoice.total_cents)) }}</dd>
      </dl>
      <p v-if="data.invoice.notes" class="invoice-doc__notes">{{ data.invoice.notes }}</p>
      <p class="muted">{{ t('payBefore') }} {{ formatDate(String(data.invoice.due_date)) }}, {{ t('mentioning') }} {{ data.invoice.invoice_number }}.</p>
    </article>
  </section>
</template>
