<script setup lang="ts">
defineProps<{ label: string; value: string; hint?: string; tone?: 'good' | 'warn' }>()
</script>

<template>
  <div class="tile" :class="tone ? `tile--${tone}` : ''">
    <div class="tile__label">{{ label }}</div>
    <div class="tile__value">{{ value }}</div>
    <div v-if="hint" class="tile__hint">{{ hint }}</div>
  </div>
</template>
