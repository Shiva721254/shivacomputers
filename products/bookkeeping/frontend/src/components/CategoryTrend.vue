<script setup lang="ts">
import { t } from '../i18n'
import { categoryLabel } from '../insights'
import { formatCents } from '../money'

interface CategoryRow { category: string; totalCents: number; payeeCount: number; months: number[] }
const props = defineProps<{ months: string[]; categories: CategoryRow[] }>()

const BAR_WIDTH = 12
const BAR_GAP = 2
const HEIGHT = 32

// Each category gets its own small chart (small multiples): the shape of its trend is what matters.
function barHeight(row: CategoryRow, cents: number): number {
  const largest = Math.max(...row.months)
  return largest > 0 ? Math.max(cents > 0 ? 2 : 0, Math.round((cents / largest) * HEIGHT)) : 0
}

function monthLabel(month: string): string {
  const [year, m] = month.split('-')
  return `${m}-${year}`
}

const chartWidth = (): number => props.months.length * (BAR_WIDTH + BAR_GAP)
</script>

<template>
  <div class="card trend">
    <div class="trend__head muted"><span>{{ t('categoryLabel') }}</span><span v-if="months.length">{{ monthLabel(months[0]) }} – {{ monthLabel(months[months.length - 1]) }}</span><span class="num">{{ t('totalSpent') }}</span></div>
    <div v-for="row in categories" :key="row.category" class="trend__row">
      <span class="trend__name">{{ categoryLabel(row.category) }} <small class="muted">({{ row.payeeCount }})</small></span>
      <svg class="trend__chart" :viewBox="`0 0 ${chartWidth()} ${HEIGHT}`" :width="chartWidth()" :height="HEIGHT" role="img" :aria-label="categoryLabel(row.category)">
        <rect v-for="(cents, i) in row.months" :key="months[i]" class="trend__hit" :x="i * (BAR_WIDTH + BAR_GAP)" y="0" :width="BAR_WIDTH + BAR_GAP" :height="HEIGHT">
          <title>{{ monthLabel(months[i]) }}: {{ formatCents(cents) }}</title>
        </rect>
        <rect v-for="(cents, i) in row.months" :key="`bar-${months[i]}`" class="trend__bar" :x="i * (BAR_WIDTH + BAR_GAP)" :y="HEIGHT - barHeight(row, cents)" :width="BAR_WIDTH" :height="barHeight(row, cents)" rx="2" />
      </svg>
      <span class="num">{{ formatCents(row.totalCents) }}</span>
    </div>
  </div>
</template>
