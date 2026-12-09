<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import BalanceChart from '../components/BalanceChart.vue'
import ErrorBanner from '../components/ErrorBanner.vue'
import StatTile from '../components/StatTile.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import type { MessageKey } from '../i18n/messages'
import { fillTemplate, type Forecast } from '../insights'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

const { error, run } = useAction()
const data = ref<Forecast | null>(null)

function balanceNote(f: Forecast): string {
  return f.balanceSource === 'statement' ? fillTemplate(t('balanceFromStatement'), { date: formatDate(f.balanceDate) }) : t('balanceFromLedger')
}

function horizonHint(h: Forecast['horizons'][number]): string {
  return fillTemplate(t('forecastInOut'), { in: formatCents(h.inCents), out: formatCents(h.outCents) })
}

onMounted(() => run(async () => {
  data.value = await api<Forecast>('GET', companyPath('/bank/forecast'))
}))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('forecastNav') }}</h1>
      <RouterLink to="/bank/insights" class="secondary">{{ t('spendingNav') }}</RouterLink>
    </header>
    <p class="muted">{{ t('forecastHelp') }}</p>
    <ErrorBanner :message="error" />
    <template v-if="data">
      <div class="tiles">
        <StatTile :label="t('startBalance')" :value="formatCents(data.startCents)" :hint="balanceNote(data)" />
        <StatTile v-for="h in data.horizons" :key="h.days" :label="fillTemplate(t('forecastIn'), { days: String(h.days) })" :value="formatCents(h.endCents)" :hint="horizonHint(h)" :tone="h.endCents < 0 ? 'warn' : undefined" />
      </div>
      <p class="muted section-title">
        {{ t('lowestPoint') }}: <strong :class="{ negative: data.lowest.balanceCents < 0 }">{{ formatCents(data.lowest.balanceCents) }}</strong> ({{ formatDate(data.lowest.date) }})
      </p>
      <h2 class="section-title">{{ t('balanceChartTitle') }}</h2>
      <BalanceChart :points="data.weekly" />
      <h2 class="section-title">{{ t('expectedItems') }}</h2>
      <div v-if="data.items.length" class="table-scroll">
        <table class="table">
          <thead><tr><th>{{ t('date') }}</th><th>{{ t('description') }}</th><th>{{ t('kindLabel') }}</th><th class="num">{{ t('amountShort') }}</th></tr></thead>
          <tbody>
            <tr v-for="(item, i) in data.items" :key="i">
              <td>{{ formatDate(item.date) }}</td><td>{{ item.label }}</td>
              <td><span class="badge" :class="item.type === 'subscription' ? 'badge--one_off' : item.type === 'overdue_invoice' ? 'badge--repeat' : 'badge--subscription'">{{ t(`item_${item.type}` as MessageKey) }}</span></td>
              <td class="num" :class="{ negative: item.cents < 0 }">{{ formatCents(item.cents) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <p v-else class="muted">{{ t('noForecastItems') }}</p>
    </template>
  </section>
</template>
