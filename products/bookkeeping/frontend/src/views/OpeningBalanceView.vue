<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api } from '../api/client'
import type { OpeningBalance, OpeningBalanceAccount } from '../api/types'
import ErrorBanner from '../components/ErrorBanner.vue'
import OpeningInvoices from '../components/OpeningInvoices.vue'
import { useAction } from '../components/useAction'
import { language, t } from '../i18n'
import { centsToInput, formatCents, parseAmount } from '../money'
import { companyPath } from '../stores/session'

const { busy, error, fieldErrors, run } = useAction()
const state = ref<OpeningBalance | null>(null)
const inputs = ref<Record<string, string>>({})
const result = ref('')

const assets = computed(() => accountsOfType('asset'))
const liabilities = computed(() => accountsOfType('liability'))
const equityCents = computed(() => sumOf(assets.value) - sumOf(liabilities.value))

function accountsOfType(type: OpeningBalanceAccount['type']): OpeningBalanceAccount[] {
  return state.value?.accounts.filter((a) => a.type === type) ?? []
}

function centsOf(code: string): number {
  const cents = parseAmount(inputs.value[code] || '0')
  return Number.isNaN(cents) ? 0 : cents
}

function sumOf(accounts: OpeningBalanceAccount[]): number {
  return accounts.reduce((sum, a) => sum + centsOf(a.code), 0)
}

function accountName(a: OpeningBalanceAccount): string {
  return language.value === 'nl' ? a.nameNl : a.nameEn
}

function show(data: OpeningBalance): void {
  state.value = data
  inputs.value = Object.fromEntries(data.accounts.map((a) => [a.code, centsToInput(a.amountCents)]))
}

async function reload(): Promise<void> {
  const data = await run(() => api<OpeningBalance>('GET', companyPath('/opening-balance')))
  if (data) {
    show(data)
  }
}

onMounted(reload)

async function save(): Promise<void> {
  result.value = ''
  const lines = Object.entries(inputs.value).map(([accountCode, amount]) => ({ accountCode, amount: amount.trim() || '0' }))
  const data = await run(() => api<OpeningBalance>('PUT', companyPath('/opening-balance'), { lines }))
  if (data) {
    show(data)
    result.value = data.entryNumber ? `${t('openingSaved')} #${data.entryNumber}` : t('openingUnchanged')
  }
}
</script>

<template>
  <section class="page page--narrow">
    <h1>{{ t('openingBalance') }}</h1>
    <p class="muted">{{ t('openingHelp') }}</p>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <form v-if="state" class="card form" @submit.prevent="save">
      <p>
        {{ t('openingDate') }}: <strong>{{ state.date }}</strong> ·
        {{ state.posted ? t('openingPosted') : t('openingNotPosted') }}
      </p>
      <h2>{{ t('openingAssets') }}</h2>
      <label v-for="a in assets" :key="a.code">{{ a.code }} {{ accountName(a) }}
        <input v-model="inputs[a.code]" inputmode="decimal" placeholder="0,00" />
      </label>
      <h2>{{ t('openingLiabilities') }}</h2>
      <label v-for="a in liabilities" :key="a.code">{{ a.code }} {{ accountName(a) }}
        <input v-model="inputs[a.code]" inputmode="decimal" placeholder="0,00" />
      </label>
      <p><strong>{{ t('ownerEquity') }}: {{ formatCents(equityCents) }}</strong></p>
      <div class="actions">
        <button class="primary" :disabled="busy">{{ t('save') }}</button>
        <span v-if="result" class="muted">{{ result }}</span>
      </div>
    </form>
    <OpeningInvoices v-if="state" :start-date="state.date" @added="reload" />
  </section>
</template>
