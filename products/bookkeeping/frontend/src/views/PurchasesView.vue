<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api/client'
import type { DocumentLineInput, PurchaseRow } from '../api/types'
import ErrorBanner from '../components/ErrorBanner.vue'
import LineEditor from '../components/LineEditor.vue'
import ReceiptCell from '../components/ReceiptCell.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

const { busy, error, fieldErrors, run } = useAction()
const purchases = ref<PurchaseRow[]>([])
const showForm = ref(useRoute().query.new === '1')
const today = new Date().toISOString().slice(0, 10)
const emptyLine = (): DocumentLineInput => ({ description: '', amount: '', vatCode: 'purchase_21' })
const form = ref({ reference: '', date: today, paidFromBank: true, lines: [emptyLine()] })

async function load(): Promise<void> {
  purchases.value = (await api<{ purchases: PurchaseRow[] }>('GET', companyPath('/purchases'))).purchases
}

async function book(): Promise<void> {
  const result = await run(() => api('POST', companyPath('/purchases'), form.value))
  if (result) {
    form.value = { reference: '', date: today, paidFromBank: true, lines: [emptyLine()] }
    showForm.value = false
    await run(load)
  }
}

onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('purchases') }}</h1>
      <button v-if="!showForm" class="primary" @click="showForm = true">+ {{ t('newPurchase') }}</button>
    </header>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <form v-if="showForm" class="card form" @submit.prevent="book">
      <div class="row">
        <label>{{ t('reference') }}<input v-model="form.reference" required /></label>
        <label>{{ t('date') }}<input v-model="form.date" type="date" /></label>
      </div>
      <label class="check"><input v-model="form.paidFromBank" type="checkbox" /> {{ t('paidFromBank') }}</label>
      <LineEditor v-model="form.lines" kind="purchase" :errors="fieldErrors" />
      <div class="actions">
        <button class="primary" :disabled="busy">{{ t('book') }}</button>
        <button type="button" class="link" @click="showForm = false">{{ t('cancel') }}</button>
      </div>
    </form>
    <table v-if="purchases.length" class="table">
      <thead><tr><th>{{ t('date') }}</th><th>{{ t('reference') }}</th><th class="num">{{ t('total') }}</th><th>{{ t('receipt') }}</th></tr></thead>
      <tbody>
        <tr v-for="p in purchases" :key="p.id">
          <td>{{ formatDate(p.purchase_date) }}</td><td>{{ p.reference }}</td><td class="num">{{ formatCents(p.total_cents) }}</td>
          <td><ReceiptCell :purchase-id="p.id" :document-id="p.document_id" @done="run(load)" /></td>
        </tr>
      </tbody>
    </table>
    <p v-else-if="!showForm" class="muted">{{ t('empty') }}</p>
  </section>
</template>
