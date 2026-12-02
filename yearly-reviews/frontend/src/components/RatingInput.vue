<script setup lang="ts">
// 4-point scale as a row of labelled buttons (a radio group for assistive technology).
const props = defineProps<{
  modelValue: number | null
  labels: string[]
  disabled?: boolean
  name: string
  tone?: 'self' | 'manager' | 'agreed'
}>()
const emit = defineEmits<{ 'update:modelValue': [value: number | null] }>()

function choose(value: number) {
  if (props.disabled) return
  emit('update:modelValue', props.modelValue === value ? null : value)
}

function onKey(e: KeyboardEvent, value: number) {
  if (e.key === 'ArrowRight' || e.key === 'ArrowDown') {
    e.preventDefault()
    choose(Math.min(4, value + 1))
  } else if (e.key === 'ArrowLeft' || e.key === 'ArrowUp') {
    e.preventDefault()
    choose(Math.max(1, value - 1))
  }
}
</script>

<template>
  <div class="rating" :class="[tone ?? 'self', { disabled }]" role="radiogroup" :aria-label="name">
    <button
      v-for="(label, i) in labels"
      :key="i"
      type="button"
      role="radio"
      class="rating-option"
      :class="{ selected: modelValue === i + 1 }"
      :aria-checked="modelValue === i + 1"
      :tabindex="(modelValue ?? 1) === i + 1 ? 0 : -1"
      :disabled="disabled && modelValue !== i + 1"
      @click="choose(i + 1)"
      @keydown="onKey($event, i + 1)"
    >
      <span class="rating-value">{{ i + 1 }}</span>
      <span class="rating-label">{{ label }}</span>
    </button>
  </div>
</template>
