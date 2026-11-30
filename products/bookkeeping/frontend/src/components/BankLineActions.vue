<script setup lang="ts">
import { computed, ref } from 'vue'
import { api } from '../api/client'
import { t } from '../i18n'
import { vatCodeLabel, vatCodes } from '../i18n/vatCodes'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'
import { useAction } from './useAction'

interface OpenInvoice { id: number; invoice_number: string; total_cents: number; status: string; customer: string }

const props = defineProps<{ lineId: number; amountCents: number; invoices: OpenInvoice[] }>()
const emit = defineEmits<{ done: [] }>()

// Same expense accounts as the default chart of accounts.
const EXPENSE_ACCOUNTS = ['4000', '4100', '4200', '4300', '4400'] as const

const { busy, error, run } = useAction()
const open = ref(false)
const form = ref({ vatCode: 'purchase_21', accountCode: '4000', description: '', invoiceId: 0 })
const candidates = computed(() => props.invoices.filter((i) => i.status === 'issued' && Number(i.total_cents) === props.amountCents))

async function send(action: 'expense' | 'match' | 'ignore'): Promise<void> {
  const ok = await run(() => api('POST', companyPath(`/bank/${props.lineId}/${action}`), form.value))
  if (ok) {
    open.value = false
    emit('done')
  }
}
</script>

<template>
  <button v-if="!open" class="link" @click="open = true">{{ t('handle') }}</button>
  <div v-else class="line-actions">
    <p v-if="error" class="banner banner--error">{{ error }}</p>
    <template v-if="amountCents < 0">
      <select v-model="form.accountCode">
        <option v-for="code in EXPENSE_ACCOUNTS" :key="code" :value="code">{{ code }} · {{ t(`account${code}`) }}</option>
      </select>
      <select v-model="form.vatCode">
        <option v-for="code in vatCodes('purchase')" :key="code" :value="code">{{ vatCodeLabel(code) }}</option>
      </select>
      <input v-model="form.description" :placeholder="t('description')" />
      <button class="primary" :disabled="busy" @click="send('expense')">{{ t('bookAsCost') }}</button>
    </template>
    <template v-else>
      <select v-model.number="form.invoiceId">
        <option :value="0" disabled>{{ candidates.length ? t('chooseInvoice') : t('noInvoiceSameAmount') }}</option>
        <option v-for="i in candidates" :key="i.id" :value="i.id">{{ i.invoice_number }} · {{ i.customer }} · {{ formatCents(Number(i.total_cents)) }}</option>
      </select>
      <button class="primary" :disabled="busy || !form.invoiceId" @click="send('match')">{{ t('linkInvoice') }}</button>
    </template>
    <button class="secondary" :disabled="busy" @click="send('ignore')">{{ t('ignore') }}</button>
    <button class="link" @click="open = false">{{ t('cancel') }}</button>
  </div>
</template>
