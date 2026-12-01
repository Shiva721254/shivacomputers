<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { api } from '../api/client'
import ErrorBanner from '../components/ErrorBanner.vue'
import { useAction } from '../components/useAction'
import { formatDate } from '../dates'
import { t } from '../i18n'
import { companyPath } from '../stores/session'

interface Entry { id: number; work_date: string; minutes: number; description: string }
interface Progress { hours: number; required: number; percent: number; onTrack: boolean }

const { busy, error, fieldErrors, run } = useAction()
const year = ref(Math.max(2027, new Date().getFullYear()))
const entries = ref<Entry[]>([])
const progress = ref<Progress | null>(null)
const form = ref({ date: new Date().toISOString().slice(0, 10), hours: '', description: '' })

async function load(): Promise<void> {
  const data = await api<{ entries: Entry[]; progress: Progress }>('GET', `${companyPath('/hours')}?year=${year.value}`)
  entries.value = data.entries
  progress.value = data.progress
}

async function add(): Promise<void> {
  if (await run(() => api('POST', companyPath('/hours'), form.value))) {
    form.value = { ...form.value, hours: '', description: '' }
    await run(load)
  }
}

async function remove(id: number): Promise<void> {
  if (window.confirm(t('deleteConfirm')) && (await run(() => api('DELETE', companyPath(`/hours/${id}`))))) {
    await run(load)
  }
}

function hoursText(minutes: number): string {
  return (minutes / 60).toLocaleString('nl-NL', { maximumFractionDigits: 2 })
}

watch(year, () => run(load))
onMounted(() => run(load))
</script>

<template>
  <section class="page">
    <header class="page__header">
      <h1>{{ t('hours') }}</h1>
      <label class="inline">{{ t('year') }}
        <select v-model.number="year"><option v-for="y in [2026, 2027, 2028]" :key="y" :value="y">{{ y }}</option></select>
      </label>
    </header>
    <ErrorBanner :message="error" :details="fieldErrors" />
    <div v-if="progress" class="card">
      <p class="lead"><strong>{{ progress.hours.toLocaleString('nl-NL', { maximumFractionDigits: 1 }) }}</strong> / {{ progress.required }} {{ t('hoursUnit') }} ({{ progress.percent }}%)</p>
      <div class="progress"><div class="progress__bar" :class="{ 'progress__bar--warn': !progress.onTrack }" :style="{ width: `${progress.percent}%` }"></div></div>
      <p class="muted">{{ progress.onTrack ? t('onTrack') : t('behind') }}</p>
    </div>
    <form class="card form" @submit.prevent="add">
      <div class="row">
        <label>{{ t('date') }}<input v-model="form.date" type="date" /></label>
        <label>{{ t('hoursUnit') }}<input v-model="form.hours" inputmode="decimal" placeholder="7,5" /></label>
        <label>{{ t('description') }}<input v-model="form.description" /></label>
      </div>
      <div class="actions"><button class="primary" :disabled="busy">{{ t('addHours') }}</button></div>
    </form>
    <table v-if="entries.length" class="table">
      <thead><tr><th>{{ t('date') }}</th><th>{{ t('description') }}</th><th class="num">{{ t('hoursUnit') }}</th><th></th></tr></thead>
      <tbody>
        <tr v-for="e in entries" :key="e.id">
          <td>{{ formatDate(e.work_date) }}</td><td>{{ e.description }}</td><td class="num">{{ hoursText(Number(e.minutes)) }}</td>
          <td><button class="link" @click="remove(e.id)">{{ t('remove') }}</button></td>
        </tr>
      </tbody>
    </table>
  </section>
</template>
