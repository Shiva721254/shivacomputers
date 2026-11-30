<script setup lang="ts">
defineProps<{ message: string; details?: Record<string, string> }>()
</script>

<template>
  <div v-if="message" class="banner banner--error" role="alert">
    <strong>{{ message }}</strong>
    <ul v-if="details && Object.keys(details).length">
      <li v-for="(text, field) in details" :key="field">{{ field }}: {{ text }}</li>
    </ul>
  </div>
</template>
