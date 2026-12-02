<script setup lang="ts">
// Both evaluations on the same 4-point scale: the distance between the two markers is the gap to discuss.
defineProps<{
  labels: string[]
  self: number | null
  manager: number | null
  agreed?: number | null
}>()
</script>

<template>
  <div class="compare" role="img" :aria-label="`Collaborateur : ${self ?? 'non évalué'}, manager : ${manager ?? 'non évalué'}${agreed ? ', retenu : ' + agreed : ''}`">
    <div v-for="(label, i) in labels" :key="i" class="compare-cell" :class="{ agreed: agreed === i + 1 }">
      <div class="compare-markers">
        <span v-if="self === i + 1" class="marker self" title="Collaborateur">C</span>
        <span v-if="manager === i + 1" class="marker manager" title="Manager">M</span>
      </div>
      <div class="compare-track" />
      <div class="compare-label">{{ label }}</div>
    </div>
  </div>
</template>
