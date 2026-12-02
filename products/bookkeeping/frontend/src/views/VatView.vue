<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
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

async function go(to: string): Promise<void> {
  date.value = to
  await load()
}

async function markFiled(): Promise<void> {
  if (window.confirm(t('filedConfirm'))) {
    await run(() => api('POST', companyPath('/vat/filed'), { date: date.value }))
    await load()
  }
}

function usedRubrieken(r: VatReturn): string[] {
  return RUBRIEKEN.filter((code) => code in r.baseCents || code in r.vatCents)
}

/** Whole-euro form lines, in form order: one row per used rubriek, then 5a, 5b, 5c and 5g. */
const formRows = computed(() => {
  const r = result.value
  if (!r) return []
  const rows = usedRubrieken(r).map((code) => ({ code, omzet: r.form[`${code}_omzet`], btw: r.form[`${code}_btw`] }))
  return [...rows, ...['5a', '5b', '5c', '5g'].map((code) => ({ code, omzet: undefined, btw: r.form[code] }))]
})

const korMessage = computed(() => {
  const k = result.value?.kor
  if (!k || k.status === 'ok') return null
  const text = t(k.status === 'exceeded' ? 'korExceeded' : 'korWarning')
  return text.replace('{turnover}', formatCents(k.turnoverCents)).replace('{threshold}', formatCents(k.thresholdCents))
})

function print(): void {
  window.print()
}

onMounted(load)
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('vat') }}</h1>
      <div class="inline no-print">
        <button class="secondary" :disabled="busy || !result" @click="result && go(result.previousDate)">‹ {{ t('previousPeriod') }}</button>
        <label class="inline">{{ t('period') }} <input v-model="date" type="date" @change="load" /></label>
        <button class="secondary" :disabled="busy || !result" @click="result && go(result.nextDate)">{{ t('nextPeriod') }} ›</button>
      </div>
    </header>
    <ErrorBanner :message="error" />
    <p v-if="korMessage" class="banner banner--warning" role="status">{{ korMessage }}</p>
    <div v-if="result" class="card">
      <p class="lead">
        {{ result.period }} · {{ t('deadline') }}: <strong>{{ formatDate(result.deadline) }}</strong>
        <span class="badge" :class="result.filed ? 'badge--credited' : 'badge--issued'">{{ result.filed ? t('filedBadge') : t('notFiled') }}</span>
      </p>

      <h2>{{ t('formFigures') }}</h2>
      <p class="muted small">{{ t('formHint') }}</p>
      <table class="table">
        <thead><tr><th>{{ t('rubriek') }}</th><th class="num">{{ t('turnover') }}</th><th class="num">{{ t('vatAmount') }}</th></tr></thead>
        <tbody>
          <tr v-for="row in formRows" :key="row.code" :class="{ strong: row.code === '5g' }">
            <td>{{ row.code }}</td>
            <td class="num">{{ row.omzet === undefined ? '' : `€ ${row.omzet}` }}</td>
            <td class="num">{{ row.btw === undefined ? '' : `€ ${row.btw}` }}</td>
          </tr>
        </tbody>
      </table>

      <details>
        <summary>{{ t('exactAmounts') }}</summary>
        <table class="table">
          <thead><tr><th>{{ t('rubriek') }}</th><th class="num">{{ t('turnover') }}</th><th class="num">{{ t('vatAmount') }}</th></tr></thead>
          <tbody>
            <tr v-for="code in usedRubrieken(result)" :key="code">
              <td>{{ code }}</td>
              <td class="num">{{ formatCents(result.baseCents[code] ?? 0) }}</td>
              <td class="num">{{ code in result.vatCents ? formatCents(result.vatCents[code] ?? 0) : '' }}</td>
            </tr>
          </tbody>
        </table>
        <dl class="totals">
          <dt>{{ t('owed') }}</dt><dd>{{ formatCents(result.owedCents) }}</dd>
          <dt>{{ t('reclaimable') }}</dt><dd>{{ formatCents(result.reclaimableCents) }}</dd>
        </dl>
      </details>

      <div class="actions no-print">
        <button class="secondary" type="button" @click="print">{{ t('print') }}</button>
        <button v-if="!result.filed" class="secondary" :disabled="busy" @click="markFiled">{{ t('markFiled') }}</button>
      </div>
    </div>
  </section>
</template>
