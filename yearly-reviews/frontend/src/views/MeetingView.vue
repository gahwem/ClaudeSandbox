<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'
import { ApiError, api, errorText, fmtDate, type MeetingAnswer, type Meeting, type MeetingItem, type MeetingStep, type Objective } from '../api'
import CompareScale from '../components/CompareScale.vue'
import RatingInput from '../components/RatingInput.vue'
import ReviewSteps from '../components/ReviewSteps.vue'
import { scaleLabels } from '../store'

// Meeting mode: both evaluations side by side, step by step, with open questions to guide the discussion.
// The manager drives and takes notes; the employee can follow the same screen live from their own computer.
const route = useRoute()
const router = useRouter()
const id = computed(() => Number(route.params.id))

const meeting = ref<Meeting | null>(null)
const error = ref('')
const view = ref<'guide' | 'summary'>('guide')
const stepIndex = ref(0)

async function load(initial = false) {
  try {
    const m = await api.meeting(id.value)
    // While the manager edits, never overwrite what is on screen with an older server copy.
    if (!initial && m.review.permissions.canEditMeeting && meeting.value) {
      meeting.value.review = m.review
      meeting.value.stats = m.stats
      return
    }
    meeting.value = m
    if (initial) {
      view.value = m.review.meetingStatus === 'Completed' ? 'summary' : 'guide'
      const fromQuery = Number(route.query.step)
      if (!Number.isNaN(fromQuery) && fromQuery >= 0 && fromQuery < m.steps.length) stepIndex.value = fromQuery
    }
    error.value = ''
  } catch (e) {
    error.value = errorText(e)
  }
}

let poll: number | undefined
onMounted(async () => {
  await load(true)
  // Read-only viewers (the employee) follow the meeting live.
  poll = window.setInterval(() => {
    const m = meeting.value
    if (m && !m.review.permissions.canEditMeeting && m.review.meetingStatus === 'InProgress' && document.visibilityState === 'visible') load()
  }, 5000)
})
onBeforeUnmount(() => window.clearInterval(poll))

watch(stepIndex, (i) => {
  router.replace({ query: { ...route.query, step: String(i) } })
  window.scrollTo({ top: 0 })
})

const r = computed(() => meeting.value?.review)
const canEdit = computed(() => !!r.value?.permissions.canEditMeeting)
const step = computed<MeetingStep | null>(() => meeting.value?.steps[stepIndex.value] ?? null)
const firstName = computed(() => r.value?.employee.displayName.split(' ')[0] ?? '')

const alignmentClass: Record<string, string> = { Major: 'major', Slight: 'slight', Aligned: 'aligned', Missing: 'missing', NotApplicable: 'text' }

function stepBadge(s: MeetingStep) {
  const major = s.items.filter((i) => i.alignment === 'Major').length
  const attention = s.items.filter((i) => i.attention && i.alignment !== 'Major').length
  return { major, attention, discussed: s.items.filter((i) => i.meeting.discussed).length, total: s.items.length }
}
function stepDone(s: MeetingStep) {
  if (s.items.length) return s.items.every((i) => i.meeting.discussed)
  if (s.key === 'next') return (meeting.value?.nextObjectives.length ?? 0) > 0
  return !!s.note?.discussed
}

// ---- saving: each item/note is saved shortly after the last change, with its full state.
const timers = new Map<string, number>()
const pending = new Map<string, MeetingAnswer>()
const saving = ref(0)
const savedAt = ref<Date | null>(null)

function queue(key: string, answer: MeetingAnswer, delay = 700) {
  if (!canEdit.value) return
  pending.set(key, answer)
  window.clearTimeout(timers.get(key))
  timers.set(key, window.setTimeout(() => send(key), delay))
}
async function send(key: string) {
  const answer = pending.get(key)
  pending.delete(key)
  timers.delete(key)
  if (!answer) return
  saving.value++
  try {
    await api.saveMeetingItem(id.value, key, { ...answer, checkedPrompts: [...answer.checkedPrompts] })
    savedAt.value = new Date()
    error.value = ''
  } catch (e) {
    error.value = errorText(e)
  } finally {
    saving.value--
  }
}
async function flushAll() {
  await Promise.all([...pending.keys()].map((k) => send(k)))
  if (summaryTimer) await saveSummary()
}
onBeforeRouteLeave(flushAll)

function togglePrompt(key: string, answer: MeetingAnswer, index: number) {
  const set = new Set(answer.checkedPrompts)
  if (set.has(index)) set.delete(index)
  else set.add(index)
  answer.checkedPrompts = [...set].sort((a, b) => a - b)
  queue(key, answer, 200)
}
function setAgreed(item: MeetingItem, v: number | null) {
  item.meeting.rating = v
  if (v != null) item.meeting.discussed = true
  queue(item.key, item.meeting, 150)
}
function toggleDiscussed(key: string, answer: MeetingAnswer) {
  answer.discussed = !answer.discussed
  queue(key, answer, 100)
}
/** Suggest the agreed value when both sides already agree, so the manager only confirms. */
function suggestion(item: MeetingItem) {
  return item.self?.rating != null && item.self.rating === item.manager?.rating ? item.self.rating : null
}

// ---- summary
let summaryTimer: number | undefined
function summaryChanged() {
  window.clearTimeout(summaryTimer)
  summaryTimer = window.setTimeout(saveSummary, 800)
}
async function saveSummary() {
  window.clearTimeout(summaryTimer)
  summaryTimer = undefined
  if (!meeting.value || !canEdit.value) return
  saving.value++
  try {
    await api.saveSummary(id.value, meeting.value.summary)
    savedAt.value = new Date()
  } catch (e) {
    error.value = errorText(e)
  } finally {
    saving.value--
  }
}

// ---- next year's objectives
const draft = ref({ title: '', successMeasure: '' })
async function addObjective() {
  if (!draft.value.title.trim() || !meeting.value) return
  try {
    const o = await api.addObjective(id.value, draft.value)
    meeting.value.nextObjectives.push(o)
    draft.value = { title: '', successMeasure: '' }
  } catch (e) {
    error.value = errorText(e)
  }
}
async function saveObjective(o: Objective) {
  if (!o.title.trim()) return
  try {
    await api.updateObjective(id.value, o.id, o)
  } catch (e) {
    error.value = errorText(e)
  }
}
async function removeObjective(o: Objective) {
  if (!meeting.value) return
  try {
    await api.deleteObjective(id.value, o.id)
    meeting.value.nextObjectives = meeting.value.nextObjectives.filter((x) => x.id !== o.id)
  } catch (e) {
    error.value = errorText(e)
  }
}

// ---- completion & signatures
const completeOpen = ref(false)
const completeMissing = ref<string[]>([])
const busy = ref(false)
const undiscussed = computed(() => meeting.value?.steps.flatMap((s) => s.items).filter((i) => !i.meeting.discussed).length ?? 0)

async function complete() {
  busy.value = true
  completeMissing.value = []
  try {
    await flushAll()
    await api.completeMeeting(id.value)
    completeOpen.value = false
    await load(true)
  } catch (e) {
    if (e instanceof ApiError && e.details?.missing) completeMissing.value = e.details.missing
    else error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

async function reopen() {
  busy.value = true
  try {
    await api.reopenMeeting(id.value)
    await load(true)
    view.value = 'guide'
    stepIndex.value = (meeting.value?.steps.length ?? 1) - 1
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

const finalComment = ref('')
async function sign() {
  busy.value = true
  try {
    await api.sign(id.value, finalComment.value)
    await load(true)
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

const printPage = () => window.print()
const ratingLabel = (item: MeetingItem, value: number | null | undefined) => (value ? scaleLabels(item.scale)[value - 1] : 'Non évalué')
const saveText = computed(() => (saving.value > 0 || pending.size > 0 ? 'Enregistrement…' : savedAt.value ? 'Enregistré' : ''))
</script>

<template>
  <div class="page meeting-page">
    <div v-if="error" class="banner danger">{{ error }}</div>
    <div v-if="!meeting && !error" class="empty"><span class="spinner" /></div>

    <template v-if="meeting && r">
      <div class="page-head">
        <div>
          <RouterLink :to="r.permissions.role === 'Employee' ? '/' : r.permissions.role === 'Hr' ? `/hr` : '/team'" class="small back-link no-print">← Retour</RouterLink>
          <h1>Entretien de {{ r.employee.displayName }}</h1>
          <p>{{ r.campaignTitle }} · conduit par {{ r.manager.displayName }}</p>
        </div>
        <div class="row no-print">
          <span v-if="canEdit" class="small muted save-state" aria-live="polite">{{ saveText }}</span>
          <div class="tabs" role="tablist">
            <button role="tab" :aria-selected="view === 'guide'" :class="{ active: view === 'guide' }" @click="view = 'guide'">Discussion guidée</button>
            <button role="tab" :aria-selected="view === 'summary'" :class="{ active: view === 'summary' }" @click="view = 'summary'">Synthèse</button>
          </div>
        </div>
      </div>

      <div v-if="r.meetingStatus === 'InProgress' && !canEdit" class="banner info no-print">
        <span class="live-dot" aria-hidden="true" />
        <span>Vous suivez l'entretien en direct. {{ r.manager.displayName }} prend les notes ; l'écran se met à jour automatiquement.</span>
      </div>

      <!-- At-a-glance comparison -->
      <div class="glance no-print">
        <div class="card stat"><span class="value num">{{ meeting.stats.major }}</span><span class="label">écarts importants</span></div>
        <div class="card stat"><span class="value num">{{ meeting.stats.slight }}</span><span class="label">écarts légers</span></div>
        <div class="card stat"><span class="value num">{{ meeting.stats.aligned }}</span><span class="label">points alignés</span></div>
        <div class="card stat"><span class="value num">{{ meeting.stats.attention }}</span><span class="label">points d'attention</span></div>
        <div class="card stat">
          <span class="value num">{{ meeting.stats.discussed }}/{{ meeting.stats.total }}</span>
          <span class="label">sujets discutés</span>
        </div>
      </div>

      <!-- ================= GUIDED DISCUSSION ================= -->
      <div v-if="view === 'guide'" class="meeting-layout">
        <nav class="stepper no-print" aria-label="Étapes de l'entretien">
          <button
            v-for="(s, i) in meeting.steps"
            :key="s.key"
            class="stepper-item"
            :class="{ current: i === stepIndex, done: stepDone(s) }"
            :aria-current="i === stepIndex ? 'step' : undefined"
            @click="stepIndex = i"
          >
            <span class="stepper-num" aria-hidden="true">
              <svg v-if="stepDone(s)" viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12l5 5 9-10" /></svg>
              <template v-else>{{ i + 1 }}</template>
            </span>
            <span class="grow stepper-text">
              <span class="stepper-title">{{ s.title }}</span>
              <span v-if="s.items.length" class="small muted">{{ stepBadge(s).discussed }}/{{ stepBadge(s).total }} discutés</span>
            </span>
            <span v-if="stepBadge(s).major" class="chip major-chip" :title="`${stepBadge(s).major} écart(s) important(s)`">{{ stepBadge(s).major }}</span>
            <span v-else-if="stepBadge(s).attention" class="chip soon" title="Point d'attention">!</span>
          </button>
        </nav>

        <div v-if="step" class="stack step-body">
          <div class="stack" style="gap: 4px">
            <h3>Étape {{ stepIndex + 1 }} sur {{ meeting.steps.length }}</h3>
            <h2 class="step-title">{{ step.title }}</h2>
            <p class="muted">{{ step.intro }}</p>
          </div>

          <!-- Step-level guide (opening, next objectives, conclusion) -->
          <div v-if="step.noteKey && step.note" class="card stack guide-card">
            <h3>Questions pour la discussion</h3>
            <ul class="prompts">
              <li v-for="(p, i) in step.prompts" :key="i">
                <label class="prompt" :class="{ checked: step.note.checkedPrompts.includes(i) }">
                  <input type="checkbox" :checked="step.note.checkedPrompts.includes(i)" :disabled="!canEdit" @change="togglePrompt(step.noteKey!, step.note!, i)" />
                  <span>{{ p }}</span>
                </label>
              </li>
            </ul>
            <label class="field">
              Notes
              <textarea v-model="step.note.text" rows="3" :readonly="!canEdit" placeholder="Ce qui a été dit, en quelques mots" @input="queue(step.noteKey!, step.note!)" />
            </label>
            <div class="row" style="justify-content: flex-end">
              <button v-if="canEdit" class="btn sm" :class="{ primary: !step.note.discussed }" @click="toggleDiscussed(step.noteKey!, step.note!)">
                {{ step.note.discussed ? '✓ Étape faite' : 'Marquer comme faite' }}
              </button>
            </div>
          </div>

          <!-- Compared items -->
          <article v-for="item in step.items" :key="item.key" class="card meeting-item" :class="[alignmentClass[item.alignment], { discussed: item.meeting.discussed }]">
            <header class="spread item-head">
              <div class="stack" style="gap: 3px">
                <h2>{{ item.label }}</h2>
                <span class="row" style="gap: 6px">
                  <span class="chip align-chip" :class="alignmentClass[item.alignment]">{{ item.headline }}</span>
                  <span v-if="item.help" class="small muted">{{ item.help }}</span>
                </span>
              </div>
              <button v-if="canEdit" class="btn sm" :class="{ discussed: item.meeting.discussed }" @click="toggleDiscussed(item.key, item.meeting)">
                {{ item.meeting.discussed ? '✓ Discuté' : 'Marquer discuté' }}
              </button>
              <span v-else-if="item.meeting.discussed" class="chip ok">✓ Discuté</span>
            </header>

            <CompareScale v-if="item.kind === 'Rating'" :labels="scaleLabels(item.scale)" :self="item.self?.rating ?? null" :manager="item.manager?.rating ?? null" :agreed="item.meeting.rating" />

            <div class="sides">
              <div class="side self">
                <div class="side-head"><span class="marker self" aria-hidden="true">C</span> {{ firstName }}</div>
                <div class="small muted">{{ item.selfQuestion }}</div>
                <strong v-if="item.kind === 'Rating'">{{ ratingLabel(item, item.self?.rating) }}</strong>
                <p v-if="item.self?.text" class="pre">{{ item.self.text }}</p>
                <p v-else-if="item.kind === 'Text'" class="muted small">Pas de réponse.</p>
              </div>
              <div class="side manager">
                <div class="side-head"><span class="marker manager" aria-hidden="true">M</span> {{ r.manager.displayName.split(' ')[0] }}</div>
                <div class="small muted">{{ item.managerQuestion }}</div>
                <strong v-if="item.kind === 'Rating'">{{ ratingLabel(item, item.manager?.rating) }}</strong>
                <p v-if="item.manager?.text" class="pre">{{ item.manager.text }}</p>
                <p v-else-if="item.kind === 'Text'" class="muted small">Pas de réponse.</p>
              </div>
            </div>

            <div class="discussion">
              <div class="stack" style="gap: 6px">
                <h3>Questions pour la discussion</h3>
                <ul class="prompts">
                  <li v-for="(p, i) in item.prompts" :key="i">
                    <label class="prompt" :class="{ checked: item.meeting.checkedPrompts.includes(i) }">
                      <input type="checkbox" :checked="item.meeting.checkedPrompts.includes(i)" :disabled="!canEdit" @change="togglePrompt(item.key, item.meeting, i)" />
                      <span>{{ p }}</span>
                    </label>
                  </li>
                </ul>
              </div>
              <div class="stack" style="gap: 10px">
                <label class="field">
                  Notes de discussion
                  <textarea v-model="item.meeting.text" rows="3" :readonly="!canEdit" placeholder="Exemples évoqués, éléments de compréhension, suites" @input="queue(item.key, item.meeting)" />
                </label>
                <div v-if="item.kind === 'Rating'" class="stack" style="gap: 6px">
                  <div class="spread">
                    <span class="field-label">Appréciation retenue</span>
                    <button
                      v-if="canEdit && item.meeting.rating == null && suggestion(item)"
                      class="btn sm ghost"
                      @click="setAgreed(item, suggestion(item))"
                    >
                      Reprendre « {{ ratingLabel(item, suggestion(item)) }} »
                    </button>
                  </div>
                  <RatingInput :model-value="item.meeting.rating" :labels="scaleLabels(item.scale)" :disabled="!canEdit" :name="`Appréciation retenue : ${item.label}`" tone="agreed" @update:model-value="setAgreed(item, $event)" />
                </div>
              </div>
            </div>
          </article>

          <!-- Objectives for next year -->
          <div v-if="step.key === 'next'" class="card stack">
            <h2>Objectifs {{ meeting.nextYear }}</h2>
            <p v-if="!meeting.nextObjectives.length" class="muted small">Aucun objectif pour l'instant.</p>
            <div v-for="(o, i) in meeting.nextObjectives" :key="o.id" class="objective-row">
              <span class="objective-num">{{ i + 1 }}</span>
              <div class="grow stack" style="gap: 6px">
                <input v-model="o.title" type="text" :readonly="!canEdit" aria-label="Intitulé de l'objectif" @blur="saveObjective(o)" />
                <input v-model="o.successMeasure" type="text" :readonly="!canEdit" placeholder="Mesure du succès, échéance" aria-label="Mesure du succès" @blur="saveObjective(o)" />
              </div>
              <button v-if="canEdit" class="btn ghost sm danger" :aria-label="`Supprimer l'objectif ${i + 1}`" @click="removeObjective(o)">Supprimer</button>
            </div>
            <form v-if="canEdit" class="objective-row new" @submit.prevent="addObjective">
              <span class="objective-num">+</span>
              <div class="grow stack" style="gap: 6px">
                <input v-model="draft.title" type="text" placeholder="Nouvel objectif (ex. : Mettre en place la supervision des sauvegardes)" aria-label="Nouvel objectif" />
                <input v-model="draft.successMeasure" type="text" placeholder="Comment saurons-nous qu'il est atteint ? (mesure, échéance)" aria-label="Mesure du succès du nouvel objectif" />
              </div>
              <button class="btn primary sm" type="submit" :disabled="!draft.title.trim()">Ajouter</button>
            </form>
          </div>

          <!-- Conclusion -->
          <div v-if="step.key === 'conclusion'" class="card stack">
            <label class="field">
              Synthèse de l'entretien
              <textarea v-model="meeting.summary" rows="6" :readonly="!canEdit" placeholder="Points forts de l'année, axes de progrès, décisions prises (formation, évolution, organisation)…" @input="summaryChanged" />
            </label>
            <div v-if="canEdit" class="spread">
              <span class="small muted">Le collaborateur pourra relire la synthèse, la commenter et la signer.</span>
              <button class="btn primary" @click="completeOpen = true">Clore l'entretien</button>
            </div>
          </div>

          <div class="spread step-nav no-print">
            <button class="btn" :disabled="stepIndex === 0" @click="stepIndex--">← Précédent</button>
            <button v-if="stepIndex < meeting.steps.length - 1" class="btn primary" @click="stepIndex++">{{ meeting.steps[stepIndex + 1].title }} →</button>
            <button v-else class="btn" @click="view = 'summary'">Voir la synthèse</button>
          </div>
        </div>
      </div>

      <!-- ================= SUMMARY / REPORT ================= -->
      <div v-else class="stack report">
        <div class="card stack">
          <div class="spread">
            <h2>Synthèse</h2>
            <button class="btn sm no-print" @click="printPage">Imprimer / PDF</button>
          </div>
          <ReviewSteps :review="r" />
          <dl class="kv">
            <dt>Collaborateur</dt><dd>{{ r.employee.displayName }} · {{ r.employee.title }}</dd>
            <dt>Manager</dt><dd>{{ r.manager.displayName }} · {{ r.manager.title }}</dd>
            <dt>Entretien</dt><dd>{{ r.meetingCompletedAt ? 'terminé le ' + fmtDate(r.meetingCompletedAt) : 'en cours' }}</dd>
          </dl>
          <div>
            <h3>Synthèse de l'entretien</h3>
            <p class="pre">{{ meeting.summary || '—' }}</p>
          </div>
        </div>

        <div v-for="s in meeting.steps.filter((x) => x.items.length)" :key="s.key" class="card flush">
          <div class="card-head"><h2>{{ s.title }}</h2></div>
          <div class="table-wrap">
            <table class="report-table">
              <thead>
                <tr><th>Sujet</th><th>{{ firstName }}</th><th>Manager</th><th>Retenu</th><th>Notes</th></tr>
              </thead>
              <tbody>
                <tr v-for="item in s.items" :key="item.key">
                  <td><strong>{{ item.label }}</strong><div v-if="item.kind === 'Rating' && item.alignment === 'Major'" class="chip align-chip major">Écart important</div></td>
                  <template v-if="item.kind === 'Rating'">
                    <td>{{ ratingLabel(item, item.self?.rating) }}<div v-if="item.self?.text" class="small muted pre">{{ item.self.text }}</div></td>
                    <td>{{ ratingLabel(item, item.manager?.rating) }}<div v-if="item.manager?.text" class="small muted pre">{{ item.manager.text }}</div></td>
                    <td><strong>{{ item.meeting.rating ? ratingLabel(item, item.meeting.rating) : '—' }}</strong></td>
                  </template>
                  <template v-else>
                    <td class="small pre">{{ item.self?.text || '—' }}</td>
                    <td class="small pre">{{ item.manager?.text || '—' }}</td>
                    <td />
                  </template>
                  <td class="small pre">{{ item.meeting.text || '' }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>

        <div class="card stack">
          <h2>Objectifs {{ meeting.nextYear }}</h2>
          <ol v-if="meeting.nextObjectives.length" class="objective-list">
            <li v-for="o in meeting.nextObjectives" :key="o.id"><strong>{{ o.title }}</strong><span v-if="o.successMeasure" class="muted"> — {{ o.successMeasure }}</span></li>
          </ol>
          <p v-else class="muted">Aucun objectif fixé.</p>
          <template v-for="s in meeting.steps.filter((x) => x.note?.text)" :key="s.key">
            <div><h3>Notes · {{ s.title }}</h3><p class="pre">{{ s.note!.text }}</p></div>
          </template>
        </div>

        <!-- Signatures -->
        <div v-if="r.meetingStatus === 'Completed'" class="card stack">
          <h2>Signatures</h2>
          <div class="grid-2">
            <div class="signature" :class="{ signed: r.employeeSignedAt }">
              <strong>{{ r.employee.displayName }}</strong>
              <span>{{ r.employeeSignedAt ? 'Signé le ' + fmtDate(r.employeeSignedAt) : 'Signature en attente' }}</span>
              <p v-if="meeting.employeeFinalComment" class="pre small">« {{ meeting.employeeFinalComment }} »</p>
            </div>
            <div class="signature" :class="{ signed: r.managerSignedAt }">
              <strong>{{ r.manager.displayName }}</strong>
              <span>{{ r.managerSignedAt ? 'Signé le ' + fmtDate(r.managerSignedAt) : 'Signature en attente' }}</span>
            </div>
          </div>
          <div v-if="r.permissions.canSign" class="stack no-print">
            <label v-if="r.permissions.role === 'Employee'" class="field">
              Votre commentaire (facultatif)
              <textarea v-model="finalComment" rows="3" placeholder="Accord, désaccord ou précision sur la synthèse" />
            </label>
            <p class="small muted">
              Signer confirme que vous avez pris connaissance de la synthèse{{ r.permissions.role === 'Employee' ? ", pas forcément que vous êtes d'accord avec tout : utilisez le commentaire pour le dire" : '' }}.
            </p>
            <div class="row" style="justify-content: flex-end">
              <button v-if="r.permissions.canReopenMeeting" class="btn" :disabled="busy" @click="reopen">Rouvrir l'entretien</button>
              <button class="btn primary" :disabled="busy" @click="sign">Signer</button>
            </div>
          </div>
        </div>
      </div>
    </template>

    <div v-if="completeOpen" class="modal-backdrop" @click.self="completeOpen = false">
      <div class="modal" role="dialog" aria-modal="true" aria-labelledby="complete-title">
        <h2 id="complete-title">Clore l'entretien ?</h2>
        <p>La synthèse sera transmise à {{ firstName }} pour relecture et signature. Tant que personne n'a signé, vous pourrez encore la rouvrir.</p>
        <div v-if="undiscussed" class="banner warn">{{ undiscussed }} sujet{{ undiscussed > 1 ? 's' : '' }} n'{{ undiscussed > 1 ? 'ont' : 'a' }} pas été marqué{{ undiscussed > 1 ? 's' : '' }} comme discuté{{ undiscussed > 1 ? 's' : '' }}.</div>
        <div v-if="completeMissing.length" class="banner danger">
          <span>Il manque : <strong>{{ completeMissing.join(', ') }}</strong>.</span>
        </div>
        <div class="row" style="justify-content: flex-end">
          <button class="btn" @click="completeOpen = false">Continuer l'entretien</button>
          <button class="btn primary" :disabled="busy" @click="complete">Clore</button>
        </div>
      </div>
    </div>
  </div>
</template>
