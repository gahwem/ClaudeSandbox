<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { api, errorText, fmtDateTime, purposeLabels, type AuditEntry, type PreviewResult } from '../api'
import TokenText from '../components/TokenText.vue'
import PatientPicker from '../components/PatientPicker.vue'

const tab = ref<'try' | 'audit'>('try')
const error = ref('')

// ---- playground ----
const sample =
  'Hello, this is Karin Keller. My father Hans Keller (born 30.01.1946) needs his blood pressure tablets. ' +
  'Please call me on +41 79 555 01 22 or write to karin.keller@example.ch. He lives at Bahnhofstrasse 45, 8001 Zürich.'
const text = ref(sample)
const patientId = ref<number | null>(null)
const preview = ref<PreviewResult | null>(null)

let timer: number | undefined
async function runPreview() {
  try { preview.value = await api.preview(text.value, patientId.value); error.value = '' } catch (e) { error.value = errorText(e) }
}
watch([text, patientId], () => { clearTimeout(timer); timer = window.setTimeout(runPreview, 250) }, { immediate: true })

// ---- audit ----
const audit = ref<AuditEntry[]>([])
const open = ref<AuditEntry | null>(null)
async function loadAudit() {
  try { audit.value = await api.audit() } catch (e) { error.value = errorText(e) }
}
async function show(a: AuditEntry) {
  if (open.value?.id === a.id) { open.value = null; return }
  try { open.value = await api.auditEntry(a.id) } catch (e) { error.value = errorText(e) }
}
onMounted(loadAudit)
watch(tab, (t) => { if (t === 'audit') loadAudit() })

const status = (a: AuditEntry) =>
  a.blocked ? { label: 'blocked', cls: 'urgent' } : !a.success ? { label: 'failed', cls: 'soon' } : a.leftDevice ? { label: 'sent', cls: 'accent' } : { label: 'local only', cls: 'ok' }
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Privacy</h1>
        <p>Patient data stays on this computer. When the assistant needs the AI, only de-identified text is sent, and every request is recorded here.</p>
      </div>
      <div class="tabs">
        <button :class="{ active: tab === 'try' }" @click="tab = 'try'">Try it</button>
        <button :class="{ active: tab === 'audit' }" @click="tab = 'audit'">Audit log</button>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <div class="grid-3">
      <div class="card stack" style="gap: 6px"><h3>1 · Replace</h3><p class="small">Names, dates of birth, phone numbers, e-mail and postal addresses, insurance numbers and IBANs are swapped for placeholders, using the patient list and pattern rules.</p></div>
      <div class="card stack" style="gap: 6px"><h3>2 · Check, then send</h3><p class="small">A second, independent check looks for anything known that slipped through. If it finds something, the request is blocked and nothing is sent.</p></div>
      <div class="card stack" style="gap: 6px"><h3>3 · Restore locally</h3><p class="small">The answer comes back with placeholders. The real values are put back here, so the AI can address a letter without ever seeing the address.</p></div>
    </div>

    <template v-if="tab === 'try'">
      <div class="grid-2">
        <div class="card stack">
          <div class="spread"><h2>Text on this computer</h2><button class="btn sm ghost" @click="text = sample">Reset example</button></div>
          <textarea v-model="text" rows="9" aria-label="Text to anonymise" />
          <label class="field">Patient in focus (optional)
            <PatientPicker v-model="patientId" empty-label="None – rely on the patient list and patterns" />
          </label>
          <p class="muted small">This preview runs the same pipeline as a real request but calls no AI and stores nothing.</p>
        </div>

        <div class="card stack">
          <div class="spread">
            <h2>What would be sent</h2>
            <span v-if="preview" class="chip" :class="preview.leakCheck.ok ? 'ok' : 'urgent'">
              {{ preview.leakCheck.ok ? 'leak check passed' : 'would be blocked' }}
            </span>
          </div>
          <div class="codebox" style="min-height: 120px"><TokenText v-if="preview" :text="preview.anonymized" /></div>
          <div v-if="preview && !preview.leakCheck.ok" class="banner danger small">{{ preview.leakCheck.problems.join('; ') }}</div>
          <template v-if="preview?.replacements.length">
            <h3>Placeholder table – stays here</h3>
            <table class="small">
              <tbody>
                <tr v-for="r in preview.replacements" :key="r.token">
                  <td style="padding-left: 0; width: 1%"><span class="token">{{ r.token }}</span></td>
                  <td>{{ r.original }}</td>
                  <td class="muted" style="text-align: right">{{ r.type.toLowerCase() }}</td>
                </tr>
              </tbody>
            </table>
          </template>
          <p v-else-if="preview" class="muted small">Nothing identifying was found in this text.</p>
        </div>
      </div>

      <div class="banner warn">
        <div class="small">
          <strong>Know the limits.</strong> This is pseudonymisation by rules, not a guarantee of anonymity. Unusual names without a title or context,
          and details that identify someone indirectly (a rare condition, an employer, a job title), can remain in the text.
          Recent dates such as appointment dates are kept by default so replies stay useful; switch on “mask all dates” in Settings if you prefer.
          Use the audit log to review what was sent.
        </div>
      </div>
    </template>

    <template v-else>
      <div class="card flush">
        <table v-if="audit.length">
          <thead><tr><th>When</th><th>Purpose</th><th>Provider</th><th>Replaced</th><th>Size</th><th>Status</th></tr></thead>
          <tbody>
            <template v-for="a in audit" :key="a.id">
              <tr class="clickable" :class="{ selected: open?.id === a.id }" @click="show(a)">
                <td class="nowrap num">{{ fmtDateTime(a.timestamp) }}</td>
                <td>{{ purposeLabels[a.purpose] ?? a.purpose }}</td>
                <td>{{ a.provider === 'claude' ? 'Claude API' : 'Offline demo' }}<div class="muted small">{{ a.model }}</div></td>
                <td class="num">{{ a.replacementCount }}</td>
                <td class="num nowrap">{{ a.outboundChars.toLocaleString() }} chars</td>
                <td><span class="chip" :class="status(a).cls">{{ status(a).label }}</span></td>
              </tr>
              <tr v-if="open?.id === a.id">
                <td colspan="6" style="background: var(--surface-2)">
                  <div class="stack">
                    <div v-if="open.blocked" class="banner danger small">Blocked before sending: {{ open.blockReason }}</div>
                    <div v-if="open.error" class="banner warn small">{{ open.error }}</div>
                    <div class="row small">
                      <span v-for="(n, type) in open.entityCounts" :key="type" class="chip">{{ n }} × {{ String(type).toLowerCase() }}</span>
                      <span class="muted" v-if="open.success">{{ open.inputTokens }} tokens in · {{ open.outputTokens }} out · {{ open.durationMs }} ms</span>
                    </div>
                    <div>
                      <h3 style="margin-bottom: 5px">{{ open.leftDevice ? 'Sent to the AI provider' : 'Processed locally (not sent anywhere)' }}</h3>
                      <div class="codebox"><TokenText :text="open.outboundText ?? ''" /></div>
                    </div>
                    <div v-if="open.inboundText">
                      <h3 style="margin-bottom: 5px">Answer received</h3>
                      <div class="codebox"><TokenText :text="open.inboundText" /></div>
                    </div>
                  </div>
                </td>
              </tr>
            </template>
          </tbody>
        </table>
        <div v-else class="empty">No AI requests yet. Triage a message or draft a letter and it will appear here.</div>
      </div>
    </template>
  </div>
</template>
