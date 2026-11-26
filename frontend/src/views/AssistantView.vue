<script setup lang="ts">
import { nextTick, ref } from 'vue'
import { api, errorText, type PrivacyInfo } from '../api'
import PrivacyPanel from '../components/PrivacyPanel.vue'
import PatientPicker from '../components/PatientPicker.vue'

interface Turn { role: 'user' | 'assistant'; content: string; privacy?: PrivacyInfo }

const turns = ref<Turn[]>([])
const input = ref('')
const patientId = ref<number | null>(null)
const busy = ref(false)
const error = ref('')
const bottom = ref<HTMLElement | null>(null)

const examples = [
  'Write a text message reminding a patient about their flu vaccination.',
  'Summarise this: Mrs Meier phoned twice today on 044 380 55 21 about her results. Her daughter Ruth wants a call back before noon. She was upset about waiting.',
  'Give me a checklist for registering a new family.',
]

async function send(text?: string) {
  const content = (text ?? input.value).trim()
  if (!content || busy.value) return
  input.value = ''
  error.value = ''
  turns.value.push({ role: 'user', content })
  busy.value = true
  scroll()
  try {
    const res = await api.chat(turns.value.map((t) => ({ role: t.role, content: t.content })), patientId.value)
    turns.value.push({ role: 'assistant', content: res.reply, privacy: res.privacy })
  } catch (e) {
    error.value = errorText(e)
    turns.value.pop()
    input.value = content
  } finally {
    busy.value = false
    scroll()
  }
}

const scroll = () => nextTick(() => bottom.value?.scrollIntoView({ behavior: 'smooth', block: 'end' }))
function reset() { turns.value = []; error.value = '' }
</script>

<template>
  <div class="page" style="max-width: 860px">
    <div class="page-head">
      <div>
        <h1>Assistant</h1>
        <p>Ask for help with wording, summaries and admin procedures. Paste text as it is: identifiers are replaced before anything is sent.</p>
      </div>
      <button v-if="turns.length" class="btn" @click="reset">New conversation</button>
    </div>

    <div class="card row">
      <span class="muted small">Patient context (optional)</span>
      <span class="grow" style="max-width: 340px"><PatientPicker v-model="patientId" empty-label="None" /></span>
      <span class="muted small">Only a placeholder and an age band are shared, never the record.</span>
    </div>

    <div v-if="!turns.length" class="card stack">
      <h3>Try one of these</h3>
      <button v-for="e in examples" :key="e" class="btn" style="white-space: normal; text-align: left" @click="send(e)">{{ e }}</button>
    </div>

    <div class="chat">
      <template v-for="(t, i) in turns" :key="i">
        <div class="bubble" :class="t.role">{{ t.content }}</div>
        <div v-if="t.privacy" style="max-width: 78ch"><PrivacyPanel :info="t.privacy" /></div>
      </template>
      <div v-if="busy" class="bubble assistant muted"><span class="spinner" /> Anonymising and thinking…</div>
      <div ref="bottom" />
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <form class="card row" style="align-items: flex-end" @submit.prevent="send()">
      <textarea v-model="input" rows="3" class="grow" placeholder="Type or paste here…" aria-label="Message to the assistant"
        @keydown.enter.exact.prevent="send()" />
      <button class="btn primary" type="submit" :disabled="busy || !input.trim()">Send</button>
    </form>
  </div>
</template>
