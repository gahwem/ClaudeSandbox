<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, errorText, fmtDateTime, type Letter, type LetterTemplate, type PrivacyInfo, type Staff } from '../api'
import PrivacyPanel from '../components/PrivacyPanel.vue'
import PatientPicker from '../components/PatientPicker.vue'

const route = useRoute()
const router = useRouter()

const templates = ref<LetterTemplate[]>([])
const staff = ref<Staff[]>([])
const letters = ref<Letter[]>([])
const current = ref<Letter | null>(null)
const privacy = ref<PrivacyInfo | null>(null)
const error = ref('')
const note = ref('')
const busy = ref(false)

const form = reactive({ templateKey: 'recall', patientId: null as number | null, instructions: '', signedBy: '' })
const edit = reactive({ title: '', body: '' })
const template = computed(() => templates.value.find((t) => t.key === form.templateKey))

async function loadList() {
  try { letters.value = await api.letters() } catch (e) { error.value = errorText(e) }
}

async function open(id: number) {
  note.value = ''
  try {
    const l = await api.letter(id)
    if (current.value?.id !== l.id) privacy.value = null
    current.value = l
    edit.title = l.title
    edit.body = l.body ?? ''
  } catch (e) { error.value = errorText(e) }
}

onMounted(async () => {
  try {
    ;[templates.value, staff.value] = await Promise.all([api.letterTemplates(), api.staff()])
    form.signedBy = staff.value.find((s) => s.role === 'Practice manager')?.name ?? ''
  } catch (e) { error.value = errorText(e) }
  if (typeof route.query.patient === 'string') form.patientId = Number(route.query.patient) || null
  await loadList()
  if (route.params.id) await open(Number(route.params.id))
})
watch(() => route.params.id, (id) => { if (id) open(Number(id)); else current.value = null })

async function draft() {
  busy.value = true
  error.value = ''
  try {
    const res = await api.draftLetter({ ...form })
    current.value = res.letter
    edit.title = res.letter.title
    edit.body = res.letter.body ?? ''
    privacy.value = res.privacy
    await loadList()
    router.push(`/letters/${res.letter.id}`)
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

async function save() {
  if (!current.value) return
  try {
    current.value = await api.updateLetter(current.value.id, { ...edit })
    note.value = 'Saved'
    await loadList()
  } catch (e) { error.value = errorText(e) }
}

async function copy() {
  try { await navigator.clipboard.writeText(edit.body); note.value = 'Copied to clipboard' }
  catch { note.value = 'Could not copy automatically. Select the text and copy it manually.' }
}

async function remove() {
  if (!current.value || !confirm('Delete this letter?')) return
  try {
    await api.deleteLetter(current.value.id)
    current.value = null
    await loadList()
    router.push('/letters')
  } catch (e) { error.value = errorText(e) }
}

const print = () => window.print()
const gaps = computed(() => (edit.body.match(/<[^<>\n]{2,60}>/g) ?? []).length)
</script>

<template>
  <div class="page">
    <div class="page-head no-print">
      <div>
        <h1>Letters</h1>
        <p>Describe what the letter should say. Names, addresses and dates of birth are filled in on this computer after the draft comes back.</p>
      </div>
    </div>

    <div v-if="error" class="banner danger no-print">{{ error }}</div>

    <div class="split no-print">
      <div class="stack">
        <form class="card stack" @submit.prevent="draft">
          <h2>New letter</h2>
          <label class="field">Template
            <select v-model="form.templateKey">
              <option v-for="t in templates" :key="t.key" :value="t.key">{{ t.name }}</option>
            </select>
          </label>
          <p v-if="template" class="muted small">{{ template.description }}</p>
          <label class="field">Patient <PatientPicker v-model="form.patientId" /></label>
          <label class="field">Signed by
            <select v-model="form.signedBy">
              <option value="">Practice administration</option>
              <option v-for="s in staff" :key="s.id" :value="s.name">{{ s.name }} · {{ s.role }}</option>
            </select>
          </label>
          <label class="field">What should it say?
            <textarea v-model="form.instructions" rows="5" placeholder="e.g. Annual diabetes review is due, needs a fasting blood test first, bring current medication list." />
          </label>
          <button class="btn primary" type="submit" :disabled="busy">
            <span v-if="busy" class="spinner" />{{ busy ? 'Anonymising and drafting…' : 'Draft letter' }}
          </button>
        </form>

        <div class="card flush">
          <div class="card-head"><h2>Saved letters</h2></div>
          <RouterLink v-for="l in letters" :key="l.id" :to="`/letters/${l.id}`" class="list-item" :class="{ selected: current?.id === l.id }">
            <div class="title">{{ l.title }}</div>
            <div class="muted small">{{ fmtDateTime(l.updatedAt) }}</div>
          </RouterLink>
          <div v-if="!letters.length" class="empty small">No letters yet. Draft one above.</div>
        </div>
      </div>

      <div v-if="current" class="stack">
        <div class="card stack">
          <div class="spread">
            <input type="text" v-model="edit.title" aria-label="Letter title" style="font-weight: 650" />
            <button class="btn ghost sm danger" @click="remove">Delete</button>
          </div>
          <div v-if="gaps" class="banner warn small">
            {{ gaps }} gap{{ gaps === 1 ? '' : 's' }} marked with &lt;angle brackets&gt; still need{{ gaps === 1 ? 's' : '' }} filling in before this letter goes out.
          </div>
          <textarea v-model="edit.body" rows="24" aria-label="Letter text" style="font-family: Georgia, 'Times New Roman', serif; font-size: 1rem" />
          <div class="row">
            <button class="btn primary" @click="save">Save</button>
            <button class="btn" @click="copy">Copy text</button>
            <button class="btn" @click="print">Print</button>
            <span class="muted small">{{ note }}</span>
          </div>
        </div>
        <PrivacyPanel :info="privacy" :audit-id="current.auditId" />
      </div>
      <div v-else class="card empty">Draft a new letter or pick a saved one.</div>
    </div>

    <div class="print-only">{{ edit.body }}</div>
  </div>
</template>
