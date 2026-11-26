<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, type Patient } from '../api'

const model = defineModel<number | null>({ default: null })
defineProps<{ emptyLabel?: string }>()

const patients = ref<Patient[]>([])
onMounted(async () => {
  try { patients.value = await api.patients() } catch { /* list stays empty; page shows its own error */ }
})
</script>

<template>
  <select v-model="model">
    <option :value="null">{{ emptyLabel ?? 'No patient' }}</option>
    <option v-for="p in patients" :key="p.id" :value="p.id">{{ p.lastName }}, {{ p.firstName }} · {{ p.age }} y · {{ p.externalId }}</option>
  </select>
</template>
