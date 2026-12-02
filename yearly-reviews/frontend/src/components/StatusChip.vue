<script setup lang="ts">
import { computed } from 'vue'
import { formStatusLabel, meetingStatusLabel, type FormStatus, type MeetingStatus } from '../api'

const props = defineProps<{ form?: FormStatus; meeting?: MeetingStatus }>()

const view = computed(() => {
  if (props.form) {
    const tone = props.form === 'Submitted' ? 'ok' : props.form === 'Draft' ? 'soon' : ''
    return { label: formStatusLabel[props.form], tone }
  }
  const m = props.meeting ?? 'NotStarted'
  return { label: meetingStatusLabel[m], tone: m === 'Completed' ? 'ok' : m === 'InProgress' ? 'accent' : '' }
})
</script>

<template>
  <span class="chip" :class="view.tone">{{ view.label }}</span>
</template>
