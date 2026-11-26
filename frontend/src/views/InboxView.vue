<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, categoryLabels, errorText, fmtDateTime, isoDay, roleLabels, type InboxMessage, type PrivacyInfo, type SuggestedTask } from '../api'
import { refreshAppState } from '../store'
import PrivacyPanel from '../components/PrivacyPanel.vue'
import PatientPicker from '../components/PatientPicker.vue'

const route = useRoute()
const router = useRouter()

const messages = ref<InboxMessage[]>([])
const selected = ref<InboxMessage | null>(null)
const privacy = ref<PrivacyInfo | null>(null)
const filter = ref<'open' | 'done' | 'all'>('open')
const error = ref('')
const busy = ref(false)
const draft = ref('')
const savedNote = ref('')
const addedTasks = ref<Set<string>>(new Set())
const changingPatient = ref(false)
const patientChoice = ref<number | null>(null)

const showNew = ref(false)
const fresh = reactive({ channel: 'Email', senderName: '', senderContact: '', subject: '', body: '' })

const visible = computed(() =>
  messages.value.filter((m) => (filter.value === 'all' ? true : filter.value === 'done' ? m.status === 'Done' : m.status !== 'Done')),
)
const urgent = (m: InboxMessage) => m.urgency === 'urgent' || m.redFlags.length > 0

async function loadList() {
  try { messages.value = await api.inbox() } catch (e) { error.value = errorText(e) }
}

async function open(id: number) {
  error.value = ''
  savedNote.value = ''
  privacy.value = null
  addedTasks.value = new Set()
  changingPatient.value = false
  try {
    selected.value = await api.message(id)
    draft.value = selected.value.draftReply ?? ''
  } catch (e) {
    selected.value = null
    error.value = errorText(e)
  }
}

onMounted(async () => {
  await loadList()
  const id = Number(route.params.id)
  if (id) await open(id)
  else if (visible.value.length) router.replace(`/inbox/${visible.value[0].id}`)
})
watch(() => route.params.id, (id) => { if (id) open(Number(id)) })

function replaceInList(m: InboxMessage) {
  const i = messages.value.findIndex((x) => x.id === m.id)
  if (i >= 0) messages.value[i] = { ...m, body: null }
}

async function triage() {
  if (!selected.value) return
  busy.value = true
  error.value = ''
  try {
    const res = await api.triage(selected.value.id)
    selected.value = res.message
    draft.value = res.message.draftReply ?? ''
    privacy.value = res.privacy
    addedTasks.value = new Set()
    replaceInList(res.message)
    refreshAppState()
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

async function saveDraft() {
  if (!selected.value) return
  try {
    selected.value = await api.updateMessage(selected.value.id, { draftReply: draft.value })
    savedNote.value = 'Draft saved'
  } catch (e) { error.value = errorText(e) }
}

async function copyDraft() {
  try {
    await navigator.clipboard.writeText(draft.value)
    savedNote.value = 'Copied – paste it into your e-mail or practice system'
  } catch {
    savedNote.value = 'Could not copy automatically. Select the text and copy it manually.'
  }
}

async function setStatus(status: 'New' | 'Triaged' | 'Done') {
  if (!selected.value) return
  try {
    selected.value = await api.updateMessage(selected.value.id, { status, draftReply: draft.value })
    replaceInList(selected.value)
    refreshAppState()
  } catch (e) { error.value = errorText(e) }
}

async function savePatient() {
  if (!selected.value) return
  try {
    selected.value = await api.updateMessage(selected.value.id,
      patientChoice.value == null ? { clearPatient: true } : { patientId: patientChoice.value })
    replaceInList(selected.value)
    changingPatient.value = false
  } catch (e) { error.value = errorText(e) }
}

async function addTask(t: SuggestedTask) {
  if (!selected.value) return
  try {
    await api.createTask({
      title: t.title,
      notes: `From message: “${selected.value.subject}” (${selected.value.senderName})`,
      dueDate: isoDay(t.dueInDays),
      assignee: roleLabels[t.assigneeRole] ?? t.assigneeRole,
      priority: selected.value.urgency === 'urgent' ? 'High' : 'Normal',
      patientId: selected.value.patient?.id ?? null,
      sourceMessageId: selected.value.id,
    })
    addedTasks.value = new Set(addedTasks.value).add(t.title)
    refreshAppState()
  } catch (e) { error.value = errorText(e) }
}

async function remove() {
  if (!selected.value || !confirm('Delete this message from PracticeMate? This cannot be undone.')) return
  try {
    await api.deleteMessage(selected.value.id)
    selected.value = null
    await loadList()
    router.replace(visible.value.length ? `/inbox/${visible.value[0].id}` : '/inbox')
    refreshAppState()
  } catch (e) { error.value = errorText(e) }
}

async function createMessage() {
  if (!fresh.body.trim()) return
  try {
    const m = await api.createMessage({ ...fresh })
    showNew.value = false
    Object.assign(fresh, { channel: 'Email', senderName: '', senderContact: '', subject: '', body: '' })
    await loadList()
    filter.value = 'open'
    router.push(`/inbox/${m.id}`)
    refreshAppState()
  } catch (e) { error.value = errorText(e) }
}

const dueText = (d: number) => (d <= 0 ? 'today' : d === 1 ? 'tomorrow' : `in ${d} days`)
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Inbox</h1>
        <p>Incoming requests from patients and partners. The assistant sorts them and drafts a reply; you decide what is sent.</p>
      </div>
      <div class="row">
        <div class="tabs">
          <button :class="{ active: filter === 'open' }" @click="filter = 'open'">Open</button>
          <button :class="{ active: filter === 'done' }" @click="filter = 'done'">Done</button>
          <button :class="{ active: filter === 'all' }" @click="filter = 'all'">All</button>
        </div>
        <button class="btn" @click="showNew = true">Add message</button>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <div class="split">
      <div class="card flush">
        <RouterLink v-for="m in visible" :key="m.id" :to="`/inbox/${m.id}`" class="list-item"
          :class="{ selected: selected?.id === m.id, unread: m.status === 'New' }">
          <div class="spread">
            <span class="title">{{ m.subject || '(no subject)' }}</span>
            <span class="muted small nowrap">{{ fmtDateTime(m.receivedAt) }}</span>
          </div>
          <div class="muted small">{{ m.senderName || 'Unknown sender' }} · {{ m.channel }}</div>
          <div class="row" style="margin-top: 5px">
            <span v-if="urgent(m)" class="chip urgent">urgent</span>
            <span v-else-if="m.urgency" class="chip" :class="m.urgency">{{ m.urgency }}</span>
            <span v-if="m.category" class="chip">{{ categoryLabels[m.category] ?? m.category }}</span>
            <span v-if="m.status === 'Done'" class="chip ok">done</span>
          </div>
        </RouterLink>
        <div v-if="!visible.length" class="empty">{{ filter === 'done' ? 'Nothing marked as done yet.' : 'The inbox is clear.' }}</div>
      </div>

      <div v-if="selected" class="stack">
        <div v-if="selected.redFlags.length" class="banner danger">
          <div>
            <strong>Possible emergency: {{ selected.redFlags.join(', ') }}.</strong>
            Tell the duty clinician now and try to reach the sender by phone. This flag comes from fixed rules on this computer, not from the AI.
          </div>
        </div>

        <div class="card stack">
          <div class="spread" style="align-items: flex-start">
            <div>
              <h2>{{ selected.subject || '(no subject)' }}</h2>
              <div class="muted small">
                {{ selected.senderName || 'Unknown sender' }}<template v-if="selected.senderContact"> · {{ selected.senderContact }}</template>
                · {{ selected.channel }} · {{ fmtDateTime(selected.receivedAt) }}
              </div>
            </div>
            <button class="btn ghost sm danger" @click="remove">Delete</button>
          </div>

          <div class="row small">
            <span class="muted">Patient record:</span>
            <template v-if="!changingPatient">
              <RouterLink v-if="selected.patient" :to="`/patients/${selected.patient.id}`">{{ selected.patient.name }} ({{ selected.patient.externalId }})</RouterLink>
              <span v-else>not matched</span>
              <button class="btn ghost sm" @click="changingPatient = true; patientChoice = selected.patient?.id ?? null">Change</button>
            </template>
            <template v-else>
              <span style="width: 280px"><PatientPicker v-model="patientChoice" empty-label="Not a registered patient" /></span>
              <button class="btn sm primary" @click="savePatient">Save</button>
              <button class="btn sm ghost" @click="changingPatient = false">Cancel</button>
            </template>
          </div>

          <div class="message-body">{{ selected.body }}</div>

          <div class="row">
            <button class="btn primary" :disabled="busy" @click="triage">
              <span v-if="busy" class="spinner" />
              {{ busy ? 'Anonymising and triaging…' : selected.triagedAt ? 'Triage again' : 'Triage with assistant' }}
            </button>
            <button v-if="selected.status !== 'Done'" class="btn" @click="setStatus('Done')">Mark as done</button>
            <button v-else class="btn" @click="setStatus(selected.triagedAt ? 'Triaged' : 'New')">Reopen</button>
          </div>
        </div>

        <template v-if="selected.triagedAt">
          <div class="card stack">
            <div class="row">
              <span class="chip" :class="selected.urgency ?? ''">{{ selected.urgency }}</span>
              <span class="chip accent">{{ categoryLabels[selected.category ?? ''] ?? selected.category }}</span>
              <span v-if="selected.needsClinician" class="chip soon">needs a clinician</span>
              <span class="muted small" style="margin-left: auto">Suggested by the assistant · {{ fmtDateTime(selected.triagedAt) }}</span>
            </div>
            <div>
              <h3>Summary</h3>
              <p>{{ selected.summary }}</p>
            </div>
            <div>
              <h3>Suggested next step</h3>
              <p>{{ selected.suggestedAction }}</p>
            </div>
            <div v-if="selected.suggestedTasks.length">
              <h3 style="margin-bottom: 4px">Suggested tasks</h3>
              <div v-for="t in selected.suggestedTasks" :key="t.title" class="spread" style="padding: 5px 0">
                <span>{{ t.title }} <span class="muted small">· {{ roleLabels[t.assigneeRole] ?? t.assigneeRole }} · due {{ dueText(t.dueInDays) }}</span></span>
                <span v-if="addedTasks.has(t.title)" class="chip ok">added</span>
                <button v-else class="btn sm" @click="addTask(t)">Add task</button>
              </div>
            </div>
          </div>

          <div class="card stack">
            <div class="spread">
              <h2>Draft reply</h2>
              <span class="muted small">{{ savedNote || 'Review and edit before sending. Nothing is sent from here.' }}</span>
            </div>
            <textarea v-model="draft" rows="11" aria-label="Draft reply" />
            <div class="row">
              <button class="btn primary" @click="copyDraft">Copy reply</button>
              <button class="btn" @click="saveDraft">Save draft</button>
            </div>
          </div>

          <PrivacyPanel :info="privacy" :audit-id="selected.auditId" />
        </template>
      </div>
      <div v-else class="card empty">Select a message to read it.</div>
    </div>

    <div v-if="showNew" class="modal-backdrop" @click.self="showNew = false">
      <form class="modal" @submit.prevent="createMessage">
        <h2>Add an incoming message</h2>
        <p class="muted small">
          Paste an e-mail, a web form request or a phone note. In a live installation these would arrive automatically from the practice mailbox.
        </p>
        <div class="grid-2">
          <label class="field">Channel
            <select v-model="fresh.channel"><option>Email</option><option>Web form</option><option>Phone note</option><option>Letter</option></select>
          </label>
          <label class="field">Subject <input type="text" v-model="fresh.subject" /></label>
          <label class="field">Sender name <input type="text" v-model="fresh.senderName" /></label>
          <label class="field">Sender e-mail or phone <input type="text" v-model="fresh.senderContact" /></label>
        </div>
        <label class="field">Message <textarea v-model="fresh.body" rows="9" required /></label>
        <div class="row" style="justify-content: flex-end">
          <button type="button" class="btn ghost" @click="showNew = false">Cancel</button>
          <button type="submit" class="btn primary">Add to inbox</button>
        </div>
      </form>
    </div>
  </div>
</template>
