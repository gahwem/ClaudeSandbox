<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { api, errorText, fmtDateTime, type PmsStatus, type Settings } from '../api'
import { refreshAppState } from '../store'

const settings = ref<Settings | null>(null)
const pms = ref<PmsStatus | null>(null)
const form = reactive({ practiceName: '', aiProvider: 'demo' as Settings['aiProvider'], claudeModel: '', maskAllDates: false, apiKey: '' })
const error = ref('')
const note = ref('')
const test = ref<{ ok: boolean; text: string } | null>(null)
const testing = ref(false)

function apply(s: Settings) {
  settings.value = s
  Object.assign(form, { practiceName: s.practiceName, aiProvider: s.aiProvider, claudeModel: s.claudeModel, maskAllDates: s.maskAllDates, apiKey: '' })
}

onMounted(async () => {
  try {
    apply(await api.settings())
    pms.value = await api.pmsStatus()
  } catch (e) { error.value = errorText(e) }
})

async function save() {
  error.value = ''
  note.value = ''
  test.value = null
  try {
    apply(await api.saveSettings({
      practiceName: form.practiceName,
      aiProvider: form.aiProvider,
      claudeModel: form.claudeModel,
      maskAllDates: form.maskAllDates,
      apiKey: form.apiKey || undefined,
    }))
    note.value = 'Settings saved'
    refreshAppState()
  } catch (e) { error.value = errorText(e) }
}

async function clearKey() {
  if (!confirm('Remove the stored API key from this computer?')) return
  try { apply(await api.saveSettings({ clearApiKey: true })); note.value = 'API key removed' } catch (e) { error.value = errorText(e) }
}

async function runTest() {
  testing.value = true
  test.value = null
  try {
    const r = await api.testConnection()
    test.value = { ok: true, text: `Connected: ${r.provider === 'claude' ? 'Claude API' : 'offline demo'} (${r.model}) answered “${r.reply}”.` }
  } catch (e) {
    test.value = { ok: false, text: errorText(e) }
  } finally { testing.value = false }
}
</script>

<template>
  <div class="page" style="max-width: 820px">
    <div class="page-head">
      <div>
        <h1>Settings</h1>
        <p>Everything here is stored on this computer.</p>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <form v-if="settings" class="stack" @submit.prevent="save">
      <div class="card stack">
        <h2>Practice</h2>
        <label class="field">Practice name
          <input type="text" v-model="form.practiceName" />
        </label>
        <p class="muted small">Used in letters and replies. It is replaced by a placeholder before anything is sent to the AI.</p>
      </div>

      <div class="card stack">
        <h2>AI provider</h2>
        <label v-for="p in settings.providers" :key="p.key" class="provider" :class="{ active: form.aiProvider === p.key }">
          <input type="radio" :value="p.key" v-model="form.aiProvider" />
          <span>
            <strong>{{ p.name }}</strong>
            <span class="chip" :class="p.remote ? 'soon' : 'ok'" style="margin-left: 8px">{{ p.remote ? 'sends anonymised text' : 'nothing leaves this computer' }}</span>
            <span class="muted small" style="display: block">{{ p.description }}</span>
          </span>
        </label>

        <template v-if="form.aiProvider === 'claude'">
          <div class="grid-2">
            <label class="field">Model
              <select v-model="form.claudeModel">
                <option v-for="m in settings.models" :key="m" :value="m">{{ m }}</option>
              </select>
            </label>
            <label class="field">API key
              <input type="password" v-model="form.apiKey" autocomplete="off"
                :placeholder="settings.apiKeySource === 'settings' ? 'A key is stored. Type to replace it.' : 'sk-ant-…'" />
            </label>
          </div>
          <p class="small muted">
            <template v-if="settings.apiKeySource === 'settings'">
              A key is stored encrypted on this computer and is never shown again.
              <button type="button" class="btn sm ghost danger" @click="clearKey">Remove key</button>
            </template>
            <template v-else-if="settings.apiKeySource === 'environment'">Using the key from the ANTHROPIC_API_KEY environment variable of the server process.</template>
            <template v-else>No key yet. Create one in the Claude Console and paste it here. It is encrypted before it is stored.</template>
          </p>
        </template>
      </div>

      <div class="card stack">
        <h2>Anonymisation</h2>
        <label class="row" style="align-items: flex-start; flex-wrap: nowrap">
          <input type="checkbox" v-model="form.maskAllDates" style="margin-top: 5px" />
          <span>
            <strong>Mask all dates</strong>
            <span class="muted small" style="display: block">
              Off: dates of birth and dates older than last year are masked, recent dates (appointments) are kept so replies can refer to them.
              On: every full date is replaced by a placeholder.
            </span>
          </span>
        </label>
      </div>

      <div class="row">
        <button class="btn primary" type="submit">Save settings</button>
        <button class="btn" type="button" :disabled="testing" @click="runTest"><span v-if="testing" class="spinner" />Test saved provider</button>
        <span class="muted small">{{ note }}</span>
      </div>
      <div v-if="test" class="banner" :class="test.ok ? 'ok' : 'danger'">{{ test.text }}</div>

      <div class="card stack" v-if="pms">
        <h2>Practice system connection</h2>
        <dl class="kv small">
          <dt>Connector</dt><dd>{{ pms.connector }}</dd>
          <dt>Direction</dt><dd>Read-only. PracticeMate never writes to the practice system.</dd>
          <dt>Last read</dt><dd>{{ pms.lastSync ? fmtDateTime(pms.lastSync) : 'never' }}</dd>
          <dt>Mirrored</dt><dd>{{ pms.patients }} patients · {{ pms.staff }} staff · {{ pms.appointments }} appointments</dd>
        </dl>
        <p class="muted small">This prototype reads a demo export file with invented patients. A real connector (FHIR, HL7 or a scheduled export) plugs in behind the same interface.</p>
      </div>
    </form>
  </div>
</template>

<style scoped>
.provider { display: flex; gap: 12px; align-items: flex-start; padding: 12px 14px; border: 1px solid var(--line); border-radius: 10px; cursor: pointer; }
.provider.active { border-color: var(--accent); background: var(--accent-soft); }
.provider input { margin-top: 5px; }
</style>
