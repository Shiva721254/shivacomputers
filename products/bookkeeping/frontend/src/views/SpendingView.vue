<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { api } from '../api/client'
import BankAlertList from '../components/BankAlertList.vue'
import CategoryTrend from '../components/CategoryTrend.vue'
import ErrorBanner from '../components/ErrorBanner.vue'
import StatTile from '../components/StatTile.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import type { MessageKey } from '../i18n/messages'
import { CATEGORIES, categoryLabel } from '../insights'
import { formatCents } from '../money'
import { barPercent, PERIOD_PRESETS, periodFor, type Period, type PeriodPreset } from '../spending'
import { companyPath } from '../stores/session'

type Kind = 'subscription' | 'repeat' | 'one_off'
interface Payee {
  key: string; category: string; categorySource: 'rule' | 'guess' | 'none'
  name: string; iban: string; totalCents: number; count: number; averageCents: number; perMonth: number
  firstDate: string; lastDate: string; kind: Kind
  rhythm?: 'weekly' | 'monthly' | 'quarterly' | 'yearly'; typicalCents?: number; monthlyCostCents?: number
  nextExpected?: string; confirmed?: boolean
}
interface Summary {
  spentCents: number; receivedCents: number; payeeCount: number; paymentCount: number
  subscriptionCount: number; subscriptionMonthlyCents: number; oneOffCount: number; oneOffCents: number
}
interface CategoryRow { category: string; totalCents: number; payeeCount: number; months: number[] }
interface Analytics {
  from: string; to: string; summary: Summary; payees: Payee[]
  categoryTrend: { months: string[]; categories: CategoryRow[] }
}

const TOP_COUNT = 10
const PRESET_LABELS: Record<PeriodPreset, MessageKey> = {
  thisMonth: 'periodThisMonth', last3Months: 'periodLast3Months', last12Months: 'periodLast12Months',
  thisYear: 'periodThisYear', lastYear: 'periodLastYear', all: 'periodAll', custom: 'periodCustom',
}

const { busy, error, fieldErrors, run } = useAction()
const preset = ref<PeriodPreset>('all')
const custom = ref<Period>({ from: '', to: '' })
const kindFilter = ref<Kind | 'all'>('all')
const data = ref<Analytics | null>(null)
const saved = ref('')

const top = computed(() => data.value?.payees.slice(0, TOP_COUNT) ?? [])
const largest = computed(() => top.value[0]?.totalCents ?? 0)
const subscriptions = computed(() => (data.value?.payees ?? []).filter((p) => p.kind === 'subscription')
  .sort((a, b) => (b.monthlyCostCents ?? 0) - (a.monthlyCostCents ?? 0)))
const shownPayees = computed(() => (data.value?.payees ?? []).filter((p) => kindFilter.value === 'all' || p.kind === kindFilter.value))

async function load(): Promise<void> {
  const period = periodFor(preset.value, new Date(), custom.value)
  const query = new URLSearchParams(Object.entries(period).filter(([, v]) => v !== '')).toString()
  data.value = await api<Analytics>('GET', companyPath(`/bank/analytics${query ? `?${query}` : ''}`))
}

// The owner's choice becomes a rule for this payee: past and future payments all get this category.
async function setCategory(p: Payee, event: Event): Promise<void> {
  const category = (event.target as HTMLSelectElement).value
  saved.value = ''
  await run(async () => {
    await api('PUT', companyPath('/bank/categories'), { payeeKey: p.key, category })
    await load()
    saved.value = t('categorySaved')
  })
}

function kindText(kind: Kind): string {
  return t(`kind_${kind}` as MessageKey)
}

function rhythmText(p: Payee): string {
  return p.rhythm ? t(`rhythm_${p.rhythm}` as MessageKey) : ''
}

watch([preset, custom], () => run(load), { deep: true })
onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('spendingNav') }}</h1>
      <div class="page__actions">
        <RouterLink to="/bank/forecast" class="secondary">{{ t('forecastNav') }}</RouterLink>
        <RouterLink to="/bank" class="secondary">{{ t('bankNav') }}</RouterLink>
      </div>
    </header>
    <p class="muted">{{ t('spendingHelp') }}</p>
    <BankAlertList />

    <div class="filters">
      <label>{{ t('periodShown') }}
        <select v-model="preset"><option v-for="p in PERIOD_PRESETS" :key="p" :value="p">{{ t(PRESET_LABELS[p]) }}</option></select>
      </label>
      <template v-if="preset === 'custom'">
        <label>{{ t('dateFrom') }}<input v-model.lazy="custom.from" type="date" /></label>
        <label>{{ t('dateTo') }}<input v-model.lazy="custom.to" type="date" /></label>
      </template>
      <span v-if="data" class="muted">{{ formatDate(data.from) }} – {{ formatDate(data.to) }}</span>
    </div>
    <ErrorBanner :message="error" :details="fieldErrors" />

    <template v-if="data">
      <div class="tiles">
        <StatTile :label="t('spentTotal')" :value="formatCents(data.summary.spentCents)" :hint="`${data.summary.paymentCount} ${t('paymentsWord')} · ${data.summary.payeeCount} ${t('payeesTile').toLowerCase()}`" />
        <StatTile :label="t('receivedTotal')" :value="formatCents(data.summary.receivedCents)" />
        <StatTile :label="t('subscriptionsTile')" :value="`${formatCents(data.summary.subscriptionMonthlyCents)} ${t('perMonthCost')}`" :hint="`${data.summary.subscriptionCount} × ${t('kind_subscription').toLowerCase()}`" />
        <StatTile :label="t('oneOffTile')" :value="formatCents(data.summary.oneOffCents)" :hint="`${data.summary.oneOffCount} ${t('paymentsWord')}`" />
      </div>

      <p v-if="!data.payees.length" class="muted section-title">{{ busy ? '…' : t('noSpending') }}</p>
      <template v-else>
        <h2 class="section-title">{{ t('topPayees') }}</h2>
        <ol class="bars card">
          <li v-for="p in top" :key="p.name" class="bars__row" :title="`${p.name}: ${formatCents(p.totalCents)} (${p.count}×)`">
            <span class="bars__name">{{ p.name }}</span>
            <span class="bars__track"><span class="bars__fill" :style="{ width: `${barPercent(p.totalCents, largest)}%` }" /></span>
            <span class="bars__value">{{ formatCents(p.totalCents) }}<small>{{ p.count }}×</small></span>
          </li>
        </ol>

        <h2 class="section-title">{{ t('categoryTrendTitle') }}</h2>
        <p class="muted">{{ t('categoryHelp') }}</p>
        <CategoryTrend :months="data.categoryTrend.months" :categories="data.categoryTrend.categories" />

        <h2 class="section-title">{{ t('subscriptionsTitle') }}</h2>
        <p class="muted">{{ t('subscriptionRule') }}</p>
        <div v-if="subscriptions.length" class="table-scroll">
          <table class="table">
            <thead><tr><th>{{ t('payeeName') }}</th><th>{{ t('rhythm') }}</th><th class="num">{{ t('typicalAmount') }}</th><th class="num">{{ t('monthlyCost') }}</th><th>{{ t('lastPaid') }}</th><th>{{ t('nextExpected') }}</th><th></th></tr></thead>
            <tbody>
              <tr v-for="p in subscriptions" :key="p.name">
                <td>{{ p.name }}</td><td>{{ rhythmText(p) }}</td>
                <td class="num">{{ formatCents(p.typicalCents ?? 0) }}</td><td class="num">{{ formatCents(p.monthlyCostCents ?? 0) }}</td>
                <td>{{ formatDate(p.lastDate) }}</td><td>{{ formatDate(p.nextExpected) }}</td>
                <td><span class="badge" :class="p.confirmed ? 'badge--subscription' : 'badge--repeat'">{{ p.confirmed ? t('confirmedWord') : t('likely') }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
        <p v-else class="muted">{{ t('noSubscriptions') }}</p>

        <div class="page__header section-title">
          <h2>{{ t('allPayees') }}</h2>
          <label class="inline-filter">{{ t('kindLabel') }}
            <select v-model="kindFilter">
              <option value="all">{{ t('kindAll') }}</option>
              <option v-for="k in (['subscription', 'repeat', 'one_off'] as const)" :key="k" :value="k">{{ kindText(k) }}</option>
            </select>
          </label>
        </div>
        <div v-if="saved" class="banner banner--success" role="status">{{ saved }}</div>
        <div class="table-scroll">
          <table class="table">
            <thead><tr><th>{{ t('payeeName') }}</th><th>{{ t('categoryLabel') }}</th><th>{{ t('kindLabel') }}</th><th class="num">{{ t('paymentCount') }}</th><th class="num">{{ t('perMonthFrequency') }}</th><th class="num">{{ t('averageAmount') }}</th><th class="num">{{ t('totalSpent') }}</th><th>{{ t('firstPaid') }}</th><th>{{ t('lastPaid') }}</th></tr></thead>
            <tbody>
              <tr v-for="p in shownPayees" :key="p.name">
                <td>{{ p.name }}<div v-if="p.iban" class="muted"><small>{{ p.iban }}</small></div></td>
                <td>
                  <select :value="p.category" :disabled="busy" :aria-label="`${t('categoryLabel')} ${p.name}`" @change="setCategory(p, $event)">
                    <option v-for="c in CATEGORIES" :key="c" :value="c">{{ categoryLabel(c) }}</option>
                  </select>
                  <div v-if="p.categorySource === 'guess'" class="muted"><small>{{ t('categoryGuessed') }}</small></div>
                </td>
                <td><span class="badge" :class="`badge--${p.kind}`">{{ kindText(p.kind) }}<template v-if="p.rhythm"> · {{ rhythmText(p).toLowerCase() }}</template></span></td>
                <td class="num">{{ p.count }}</td><td class="num">{{ p.perMonth.toLocaleString() }}</td>
                <td class="num">{{ formatCents(p.averageCents) }}</td><td class="num">{{ formatCents(p.totalCents) }}</td>
                <td>{{ formatDate(p.firstDate) }}</td><td>{{ formatDate(p.lastDate) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>
    </template>
  </section>
</template>
