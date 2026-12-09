<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../api/client'
import { t } from '../i18n'
import { alertText, type BankAlert } from '../insights'
import { companyPath } from '../stores/session'
import ErrorBanner from './ErrorBanner.vue'
import { useAction } from './useAction'

const { busy, error, run } = useAction()
const alerts = ref<BankAlert[]>([])

async function load(): Promise<void> {
  alerts.value = (await api<{ alerts: BankAlert[] }>('GET', companyPath('/bank/alerts'))).alerts
}

async function dismiss(alert: BankAlert): Promise<void> {
  await run(async () => {
    await api('POST', companyPath('/bank/alerts/dismiss'), { key: alert.key })
    alerts.value = alerts.value.filter((a) => a.key !== alert.key)
  })
}

onMounted(() => run(load))
defineExpose({ reload: () => run(load) })
</script>

<template>
  <section v-if="alerts.length || error" class="alerts">
    <h2 class="section-title">{{ t('alertsTitle') }} ({{ alerts.length }})</h2>
    <ErrorBanner :message="error" />
    <p class="muted">{{ t('alertsHelp') }}</p>
    <ul class="alerts__list">
      <li v-for="a in alerts" :key="a.key" class="alerts__item" :class="`alerts__item--${a.kind}`">
        <span>{{ alertText(a) }}</span>
        <button class="link" :disabled="busy" @click="dismiss(a)">{{ t('alertDismiss') }}</button>
      </li>
    </ul>
  </section>
</template>
