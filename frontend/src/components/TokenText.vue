<script setup lang="ts">
import { computed } from 'vue'

// Renders anonymised text with every [PLACEHOLDER] highlighted.
const props = defineProps<{ text: string }>()
const parts = computed(() =>
  props.text.split(/(\[(?:[A-Z]+_\d+(?:_[A-Z]+)?|PRACTICE)\])/g).map((value) => ({
    value,
    token: /^\[(?:[A-Z]+_\d+(?:_[A-Z]+)?|PRACTICE)\]$/.test(value),
  })),
)
</script>

<template>
  <span><template v-for="(p, i) in parts" :key="i"><span v-if="p.token" class="token">{{ p.value }}</span><template v-else>{{ p.value }}</template></template></span>
</template>
