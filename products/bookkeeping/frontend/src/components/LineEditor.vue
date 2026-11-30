<script setup lang="ts">
import { computed } from 'vue'
import type { DocumentLineInput } from '../api/types'
import { t } from '../i18n'
import { vatCodeLabel, vatCodes } from '../i18n/vatCodes'
import { formatCents, parseAmount, vatCents } from '../money'

// Invoice or receipt lines with live totals, so the user sees the result while typing.
const props = defineProps<{ kind: 'sales' | 'purchase'; errors: Record<string, string> }>()
const lines = defineModel<DocumentLineInput[]>({ required: true })
const codes = computed(() => vatCodes(props.kind))

const totals = computed(() => {
  const net = lines.value.reduce((sum, l) => sum + (parseAmount(l.amount) || 0), 0)
  const vat = lines.value.reduce((sum, l) => sum + vatCents(parseAmount(l.amount) || 0, l.vatCode), 0)
  return { net, vat, total: net + vat }
})

function addLine(): void {
  lines.value.push({ description: '', amount: '', vatCode: codes.value[0] })
}

function removeLine(index: number): void {
  lines.value.splice(index, 1)
}
</script>

<template>
  <div class="lines">
    <div v-for="(line, i) in lines" :key="i" class="lines__row">
      <input v-model="line.description" :placeholder="t('description')" :class="{ invalid: errors[`lines.${i}.description`] }" />
      <input v-model="line.amount" :placeholder="t('amount')" inputmode="decimal" class="num" :class="{ invalid: errors[`lines.${i}.amount`] }" />
      <select v-model="line.vatCode">
        <option v-for="code in codes" :key="code" :value="code">{{ vatCodeLabel(code) }}</option>
      </select>
      <button type="button" class="link" :disabled="lines.length === 1" @click="removeLine(i)">{{ t('remove') }}</button>
    </div>
    <button type="button" class="secondary" @click="addLine">+ {{ t('addLine') }}</button>
    <dl class="totals">
      <dt>{{ t('subtotal') }}</dt><dd>{{ formatCents(totals.net) }}</dd>
      <dt>{{ t('vatAmount') }}</dt><dd>{{ formatCents(totals.vat) }}</dd>
      <dt class="strong">{{ t('total') }}</dt><dd class="strong">{{ formatCents(totals.total) }}</dd>
    </dl>
  </div>
</template>
