<script setup lang="ts">
import { computed } from 'vue'
import { formatDate } from '../dates'
import { scaleY, type BalancePoint } from '../insights'
import { formatCents } from '../money'

const props = defineProps<{ points: BalancePoint[] }>()

const WIDTH = 640
const HEIGHT = 180
const PAD_LEFT = 8
const PAD_RIGHT = 8

const y = computed(() => scaleY(props.points.map((p) => p.balanceCents), HEIGHT))
const step = computed(() => (WIDTH - PAD_LEFT - PAD_RIGHT) / Math.max(1, props.points.length - 1))
const xOf = (i: number): number => PAD_LEFT + i * step.value
const line = computed(() => props.points.map((p, i) => `${xOf(i)},${y.value(p.balanceCents)}`).join(' '))
const hasNegative = computed(() => props.points.some((p) => p.balanceCents < 0))
const highest = computed(() => Math.max(...props.points.map((p) => p.balanceCents)))
const lowest = computed(() => Math.min(...props.points.map((p) => p.balanceCents)))
</script>

<template>
  <div class="card chart">
    <svg :viewBox="`0 -6 ${WIDTH} ${HEIGHT + 12}`" class="chart__svg" role="img">
      <line class="chart__grid" :x1="0" :x2="WIDTH" :y1="y(highest)" :y2="y(highest)" />
      <line class="chart__grid" :x1="0" :x2="WIDTH" :y1="y(lowest)" :y2="y(lowest)" />
      <line v-if="hasNegative" class="chart__grid chart__zero" :x1="0" :x2="WIDTH" :y1="y(0)" :y2="y(0)" />
      <text class="chart__label" :x="WIDTH - PAD_RIGHT" :y="y(highest) - 6" text-anchor="end">{{ formatCents(highest) }}</text>
      <text class="chart__label" :x="WIDTH - PAD_RIGHT" :y="y(lowest) + 14" text-anchor="end">{{ formatCents(lowest) }}</text>
      <polyline class="chart__line" :points="line" fill="none" />
      <g v-for="(p, i) in points" :key="p.date">
        <circle class="chart__hit" :cx="xOf(i)" :cy="y(p.balanceCents)" r="12"><title>{{ formatDate(p.date) }}: {{ formatCents(p.balanceCents) }}</title></circle>
        <circle class="chart__dot" :class="{ 'chart__dot--negative': p.balanceCents < 0 }" :cx="xOf(i)" :cy="y(p.balanceCents)" r="4" />
      </g>
    </svg>
    <div class="chart__axis muted"><span>{{ formatDate(points[0]?.date) }}</span><span>{{ formatDate(points[points.length - 1]?.date) }}</span></div>
  </div>
</template>
