<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { api, errorText, isoDay, type TaskItem } from '../api'
import { refreshAppState } from '../store'
import PatientPicker from '../components/PatientPicker.vue'

const tasks = ref<TaskItem[]>([])
const error = ref('')
const showNew = ref(false)
const fresh = reactive({ title: '', notes: '', dueDate: isoDay(1), assignee: '', priority: 'Normal' as TaskItem['priority'], patientId: null as number | null })

const columns = computed(() => [
  { key: 'Open' as const, label: 'To do', items: tasks.value.filter((t) => t.status === 'Open') },
  { key: 'InProgress' as const, label: 'In progress', items: tasks.value.filter((t) => t.status === 'InProgress') },
  { key: 'Done' as const, label: 'Done', items: tasks.value.filter((t) => t.status === 'Done') },
])

async function load() {
  try { tasks.value = await api.tasks() } catch (e) { error.value = errorText(e) }
}
onMounted(load)

async function move(t: TaskItem, status: TaskItem['status']) {
  try { await api.updateTask(t.id, { status }); await load(); refreshAppState() } catch (e) { error.value = errorText(e) }
}
async function remove(t: TaskItem) {
  if (!confirm(`Delete the task “${t.title}”?`)) return
  try { await api.deleteTask(t.id); await load(); refreshAppState() } catch (e) { error.value = errorText(e) }
}
async function create() {
  if (!fresh.title.trim()) return
  try {
    await api.createTask({ ...fresh, dueDate: fresh.dueDate || null })
    Object.assign(fresh, { title: '', notes: '', dueDate: isoDay(1), assignee: '', priority: 'Normal', patientId: null })
    showNew.value = false
    await load()
    refreshAppState()
  } catch (e) { error.value = errorText(e) }
}

function due(t: TaskItem) {
  if (!t.dueDate) return null
  const days = Math.round((new Date(t.dueDate + 'T00:00').getTime() - new Date(new Date().toDateString()).getTime()) / 86400000)
  const label = days < 0 ? `${-days}d overdue` : days === 0 ? 'Today' : days === 1 ? 'Tomorrow' : new Date(t.dueDate + 'T00:00').toLocaleDateString([], { day: '2-digit', month: 'short' })
  return { label, cls: t.status === 'Done' ? '' : days < 0 ? 'urgent' : days === 0 ? 'soon' : '' }
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Tasks</h1>
        <p>Follow-up work for the admin team. Tasks suggested during triage land here once you accept them.</p>
      </div>
      <button class="btn primary" @click="showNew = true">New task</button>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <div class="grid-3">
      <div v-for="col in columns" :key="col.key" class="stack">
        <div class="spread"><h3>{{ col.label }}</h3><span class="muted small num">{{ col.items.length }}</span></div>
        <div v-for="t in col.items" :key="t.id" class="card stack" style="gap: 8px; padding: 12px 14px">
          <div class="spread" style="align-items: flex-start">
            <strong :style="t.status === 'Done' ? 'text-decoration: line-through; opacity: .65' : ''">{{ t.title }}</strong>
            <span v-if="t.priority === 'High' && t.status !== 'Done'" class="chip urgent">high</span>
          </div>
          <p v-if="t.notes" class="muted small">{{ t.notes }}</p>
          <div class="row small muted">
            <span v-if="due(t)" class="chip" :class="due(t)!.cls">{{ due(t)!.label }}</span>
            <span>{{ t.assignee || 'Unassigned' }}</span>
            <RouterLink v-if="t.patient" :to="`/patients/${t.patient.id}`">{{ t.patient.name }}</RouterLink>
            <RouterLink v-if="t.sourceMessageId" :to="`/inbox/${t.sourceMessageId}`">source message</RouterLink>
          </div>
          <div class="row">
            <button v-if="t.status === 'Open'" class="btn sm" @click="move(t, 'InProgress')">Start</button>
            <button v-if="t.status !== 'Done'" class="btn sm" @click="move(t, 'Done')">Done</button>
            <button v-if="t.status !== 'Open'" class="btn sm ghost" @click="move(t, 'Open')">Back to to-do</button>
            <button class="btn sm ghost danger" style="margin-left: auto" @click="remove(t)">Delete</button>
          </div>
        </div>
        <div v-if="!col.items.length" class="card empty small">Nothing here.</div>
      </div>
    </div>

    <div v-if="showNew" class="modal-backdrop" @click.self="showNew = false">
      <form class="modal" @submit.prevent="create">
        <h2>New task</h2>
        <label class="field">Title <input type="text" v-model="fresh.title" required /></label>
        <label class="field">Notes <textarea v-model="fresh.notes" rows="3" /></label>
        <div class="grid-3">
          <label class="field">Due <input type="date" v-model="fresh.dueDate" /></label>
          <label class="field">Assignee <input type="text" v-model="fresh.assignee" placeholder="Name or role" /></label>
          <label class="field">Priority
            <select v-model="fresh.priority"><option>Low</option><option>Normal</option><option>High</option></select>
          </label>
        </div>
        <label class="field">Patient (optional) <PatientPicker v-model="fresh.patientId" /></label>
        <div class="row" style="justify-content: flex-end">
          <button type="button" class="btn ghost" @click="showNew = false">Cancel</button>
          <button type="submit" class="btn primary">Create task</button>
        </div>
      </form>
    </div>
  </div>
</template>
