<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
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
  seller: { name: string; address: string; kvkNumber: string; vatNumber: string; iban: string }
}

const route = useRoute()
const { busy, error, run } = useAction()
const router = useRouter()
const showSend = ref(false)
const sendTo = ref('')
const notice = ref('')
const data = ref<Detail | null>(null)
const netCents = computed(() => (data.value?.invoice.lines ?? []).reduce((sum, l) => sum + Number(l.net_cents), 0))
const vatTotal = computed(() => (data.value?.invoice.lines ?? []).reduce((sum, l) => sum + Number(l.vat_cents), 0))

onMounted(async () => {
  data.value = (await run(() => api<Detail>('GET', companyPath(`/invoices/${route.params.id}`)))) ?? null
})

const isCredit = computed(() => Number(data.value?.invoice.total_cents ?? 0) < 0)
const canCredit = computed(() => !isCredit.value && data.value?.invoice.status !== 'credited')

async function send(): Promise<void> {
  const ok = await run(() => api('POST', companyPath(`/invoices/${route.params.id}/send`), { to: sendTo.value }))
  if (ok) {
    showSend.value = false
    notice.value = t('sentOk')
  }
}

async function credit(): Promise<void> {
  if (!window.confirm(t('creditConfirm'))) {
    return
  }
  const result = await run(() => api<{ id: number }>('POST', companyPath(`/invoices/${route.params.id}/credit`)))
  if (result) {
    await router.push(`/invoices/${result.id}`)
    data.value = (await run(() => api<Detail>('GET', companyPath(`/invoices/${result.id}`)))) ?? null
  }
}

function print(): void {
  window.print()
}
</script>

<template>
  <section class="page">
    <header class="page__header no-print">
      <RouterLink to="/invoices" class="link">← {{ t('invoices') }}</RouterLink>
      <div class="actions">
        <button class="secondary" :disabled="busy" @click="showSend = !showSend">{{ t('sendEmail') }}</button>
        <button v-if="canCredit" class="secondary" :disabled="busy" @click="credit">{{ t('creditInvoice') }}</button>
        <button class="primary" @click="print">{{ t('printPdf') }}</button>
      </div>
    </header>
    <form v-if="showSend" class="card form no-print" @submit.prevent="send">
      <label>{{ t('sendTo') }}<input v-model="sendTo" type="email" :placeholder="String(data?.invoice.customer_email ?? '')" /></label>
      <div class="actions"><button class="primary" :disabled="busy">{{ t('send') }}</button></div>
    </form>
    <p v-if="notice" class="card no-print">{{ notice }}</p>
    <ErrorBanner :message="error" />
    <article v-if="data" class="card invoice-doc">
      <header class="invoice-doc__head">
        <div>
          <h2>{{ data.seller.name }}</h2>
          <p>{{ data.seller.address }}</p>
          <p>{{ t('kvkShort') }} {{ data.seller.kvkNumber }} · {{ t('vatShort') }} {{ data.seller.vatNumber }}</p>
        </div>
        <h1>{{ isCredit ? t('creditNoteTitle') : t('invoiceTitle') }}</h1>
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
      <p v-if="isCredit" class="muted">{{ t('creditNoteText') }}</p>
      <p v-else class="muted">{{ t('payBefore') }} {{ formatDate(String(data.invoice.due_date)) }}<template v-if="data.seller.iban"> {{ t('toAccount') }} {{ data.seller.iban }} {{ t('inNameOf') }} {{ data.seller.name }}</template>, {{ t('mentioning') }} {{ data.invoice.invoice_number }}.</p>
    </article>
  </section>
</template>
