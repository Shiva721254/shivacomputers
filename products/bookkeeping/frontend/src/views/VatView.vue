<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import type { VatReturn } from '../api/types'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

// Same rubrieken as the Belastingdienst form; empty ones are left out.
const RUBRIEKEN = ['1a', '1b', '1c', '1d', '1e', '2a', '3a', '3b', '3c', '4a', '4b']

const { busy, error, run } = useAction()
const date = ref(new Date().toISOString().slice(0, 10))
const result = ref<VatReturn | null>(null)

async function load(): Promise<void> {
  result.value = (await run(() => api<VatReturn>('GET', `${companyPath('/vat')}?date=${date.value}`))) ?? null
}

async function markFiled(): Promise<void> {
  if (window.confirm(t('filedConfirm'))) {
    await run(() => api('POST', companyPath('/vat/filed'), { date: date.value }))
  }
}

function usedRubrieken(r: VatReturn): string[] {
  return RUBRIEKEN.filter((code) => code in r.baseCents || code in r.vatCents)
}

onMounted(load)
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('vat') }}</h1>
      <label class="inline">{{ t('period') }} <input v-model="date" type="date" @change="load" /></label>
    </header>
    <ErrorBanner :message="error" />
    <div v-if="result" class="card">
      <p class="lead">{{ result.period }} · {{ t('deadline') }}: <strong>{{ formatDate(result.deadline) }}</strong></p>
      <table class="table">
        <thead><tr><th>{{ t('rubriek') }}</th><th class="num">{{ t('turnover') }}</th><th class="num">{{ t('vatAmount') }}</th></tr></thead>
        <tbody>
          <tr v-for="code in usedRubrieken(result)" :key="code">
            <td>{{ code }}</td>
            <td class="num">{{ formatCents(result.baseCents[code] ?? 0) }}</td>
            <td class="num">{{ code in result.vatCents ? formatCents(result.vatCents[code]) : '' }}</td>
          </tr>
        </tbody>
      </table>
      <dl class="totals">
        <dt>{{ t('owed') }}</dt><dd>{{ formatCents(result.owedCents) }}</dd>
        <dt>{{ t('reclaimable') }}</dt><dd>{{ formatCents(result.reclaimableCents) }}</dd>
        <dt class="strong">{{ t('toPay') }}</dt><dd class="strong">€ {{ result.form['5g'] }}</dd>
      </dl>
      <button class="secondary" :disabled="busy" @click="markFiled">{{ t('markFiled') }}</button>
    </div>
  </section>
</template>
