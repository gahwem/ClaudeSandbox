<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, errorText, fmtDateTime, fmtTime, type Dashboard } from '../api'

const data = ref<Dashboard | null>(null)
const error = ref('')

onMounted(async () => {
  try { data.value = await api.dashboard() } catch (e) { error.value = errorText(e) }
})

const longDate = new Date().toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'long' })
const dueLabel = (iso: string) => {
  const days = Math.round((new Date(iso + 'T00:00').getTime() - new Date(new Date().toDateString()).getTime()) / 86400000)
  return days < 0 ? `${-days} day${days === -1 ? '' : 's'} overdue` : days === 0 ? 'Today' : days === 1 ? 'Tomorrow' : `In ${days} days`
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>{{ longDate }}</h1>
        <p>{{ data?.practiceName || 'Your practice' }} · admin overview</p>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <template v-if="data">
      <div class="grid-4">
        <RouterLink to="/inbox" class="card stat">
          <span class="value">{{ data.inbox.untriaged }}</span>
          <span class="label">messages to triage</span>
        </RouterLink>
        <RouterLink to="/inbox" class="card stat" :class="{ alert: data.inbox.urgent > 0 }">
          <span class="value">{{ data.inbox.urgent }}</span>
          <span class="label">flagged urgent</span>
        </RouterLink>
        <RouterLink to="/tasks" class="card stat" :class="{ alert: data.tasks.overdue > 0 }">
          <span class="value">{{ data.tasks.open }}</span>
          <span class="label">open tasks<template v-if="data.tasks.overdue"> · {{ data.tasks.overdue }} overdue</template></span>
        </RouterLink>
        <div class="card stat">
          <span class="value">{{ data.appointments.length }}</span>
          <span class="label">appointments today</span>
        </div>
      </div>

      <div v-if="data.inbox.attention.length" class="card flush">
        <div class="card-head"><h2>Needs a person now</h2><span class="muted small">Flagged by local safety rules or triage</span></div>
        <RouterLink v-for="m in data.inbox.attention" :key="m.id" :to="`/inbox/${m.id}`" class="list-item">
          <div class="spread">
            <span class="title">{{ m.subject || '(no subject)' }}</span>
            <span class="muted small nowrap">{{ fmtDateTime(m.receivedAt) }}</span>
          </div>
          <div class="row small" style="margin-top: 3px">
            <span class="muted">{{ m.senderName }}<template v-if="m.patient"> · about {{ m.patient.name }}</template></span>
            <span v-for="f in m.redFlags" :key="f" class="chip urgent">{{ f }}</span>
            <span v-if="!m.redFlags.length" class="chip urgent">urgent</span>
          </div>
        </RouterLink>
      </div>

      <div class="grid-2">
        <div class="card flush">
          <div class="card-head"><h2>Today's appointments</h2><span class="muted small">Read from the practice system</span></div>
          <table v-if="data.appointments.length">
            <tbody>
              <tr v-for="a in data.appointments" :key="a.id">
                <td class="num nowrap" style="width: 1%">{{ fmtTime(a.start) }}</td>
                <td>
                  <RouterLink v-if="a.patient" :to="`/patients/${a.patient.id}`">{{ a.patient.name }}</RouterLink>
                  <div class="muted small">{{ a.type }} · {{ a.clinician }}</div>
                </td>
              </tr>
            </tbody>
          </table>
          <div v-else class="empty">No appointments in the practice system for today.</div>
        </div>

        <div class="stack">
          <div class="card flush">
            <div class="card-head"><h2>Next tasks</h2><RouterLink to="/tasks" class="small">All tasks</RouterLink></div>
            <table v-if="data.tasks.next.length">
              <tbody>
                <tr v-for="t in data.tasks.next" :key="t.id">
                  <td>
                    {{ t.title }}
                    <div class="muted small">{{ t.assignee || 'Unassigned' }}<template v-if="t.patient"> · {{ t.patient.name }}</template></div>
                  </td>
                  <td class="nowrap" style="width: 1%; text-align: right">
                    <span class="chip" :class="{ urgent: dueLabel(t.dueDate).includes('overdue'), soon: dueLabel(t.dueDate) === 'Today' }">{{ dueLabel(t.dueDate) }}</span>
                  </td>
                </tr>
              </tbody>
            </table>
            <div v-else class="empty">No tasks with a due date.</div>
          </div>

          <div class="card stack">
            <div class="spread"><h2>Privacy</h2><RouterLink to="/privacy" class="small">Audit log</RouterLink></div>
            <p class="muted small">
              <template v-if="data.privacy.providerIsRemote">The Claude API is active. Every request is anonymised and checked on this computer before it is sent.</template>
              <template v-else>The offline demo provider is active. Nothing leaves this computer.</template>
            </p>
            <div class="grid-3">
              <div class="stat"><span class="value" style="font-size: 1.4rem">{{ data.privacy.aiCalls }}</span><span class="label">AI requests</span></div>
              <div class="stat"><span class="value" style="font-size: 1.4rem">{{ data.privacy.identifiersMasked }}</span><span class="label">identifiers replaced</span></div>
              <div class="stat"><span class="value" style="font-size: 1.4rem">{{ data.privacy.blocked }}</span><span class="label">requests blocked</span></div>
            </div>
          </div>
        </div>
      </div>
    </template>
  </div>
</template>
