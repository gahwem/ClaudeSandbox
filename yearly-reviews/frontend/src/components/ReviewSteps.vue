<script setup lang="ts">
import { computed } from 'vue'
import { fmtShort, type ReviewHeader } from '../api'

// The four stages of a review, with dates when they are done.
const props = defineProps<{ review: ReviewHeader }>()

const steps = computed(() => {
  const r = props.review
  const signed = !!(r.employeeSignedAt && r.managerSignedAt)
  return [
    { label: 'Autoévaluation', done: r.selfStatus === 'Submitted', active: r.selfStatus !== 'Submitted', date: r.selfSubmittedAt, due: r.selfDeadline },
    { label: 'Évaluation du manager', done: r.managerStatus === 'Submitted', active: r.managerStatus !== 'Submitted', date: r.managerSubmittedAt, due: r.managerDeadline },
    {
      label: 'Entretien',
      done: r.meetingStatus === 'Completed',
      active: r.meetingStatus !== 'Completed' && r.selfStatus === 'Submitted' && r.managerStatus === 'Submitted',
      date: r.meetingCompletedAt,
      due: r.meetingDeadline,
    },
    { label: 'Signatures', done: signed, active: r.meetingStatus === 'Completed' && !signed, date: signed ? (r.employeeSignedAt! > r.managerSignedAt! ? r.employeeSignedAt : r.managerSignedAt) : null, due: null },
  ]
})
</script>

<template>
  <ol class="steps">
    <li v-for="(s, i) in steps" :key="s.label" :class="{ done: s.done, active: s.active && !s.done }">
      <span class="step-dot" aria-hidden="true">
        <svg v-if="s.done" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12l5 5 9-10" /></svg>
        <template v-else>{{ i + 1 }}</template>
      </span>
      <span class="step-text">
        <strong>{{ s.label }}</strong>
        <span class="small muted">
          <template v-if="s.done && s.date">Fait le {{ fmtShort(s.date) }}</template>
          <template v-else-if="s.due">Échéance {{ fmtShort(s.due) }}</template>
          <template v-else-if="!s.done">&nbsp;</template>
        </span>
      </span>
    </li>
  </ol>
</template>
