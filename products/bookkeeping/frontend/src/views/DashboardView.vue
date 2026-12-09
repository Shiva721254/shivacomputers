<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import type { Dashboard } from '../api/types'
import ErrorBanner from '../components/ErrorBanner.vue'
import StatTile from '../components/StatTile.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { fillTemplate } from '../insights'
import { formatCents } from '../money'
import { companyPath } from '../stores/session'

const { error, run } = useAction()
const data = ref<Dashboard | null>(null)
const alertCount = ref(0)

onMounted(async () => {
  data.value = (await run(() => api<Dashboard>('GET', companyPath('/dashboard')))) ?? null
  const alerts = await run(() => api<{ alerts: unknown[] }>('GET', companyPath('/bank/alerts')))
  alertCount.value = alerts?.alerts.length ?? 0
})
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('dashboard') }}</h1>
      <div class="actions">
        <RouterLink class="primary" to="/invoices?new=1">+ {{ t('newInvoice') }}</RouterLink>
        <RouterLink class="secondary" to="/purchases?new=1">+ {{ t('newPurchase') }}</RouterLink>
      </div>
    </header>
    <ErrorBanner :message="error" />
    <p v-if="alertCount" class="banner banner--warning">
      {{ fillTemplate(t('alertsOnDashboard'), { count: String(alertCount) }) }}
      <RouterLink to="/bank/insights">{{ t('viewAlerts') }}</RouterLink>
    </p>
    <div v-if="data" class="tiles">
      <StatTile :label="t('bank')" :value="formatCents(data.bankCents)" />
      <StatTile :label="t('receivable')" :value="formatCents(data.receivableCents)" :hint="`${data.openInvoices} ${t('openInvoices')}`" />
      <StatTile :label="t('vatReserve')" :value="formatCents(data.vatToReserveCents)" :hint="`${t('nextDeadline')}: ${formatDate(data.nextVatDeadline)}`" tone="warn" />
      <StatTile :label="t('profit')" :value="formatCents(data.profitYearToDateCents)" tone="good" />
    </div>
  </section>
</template>
