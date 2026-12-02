<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { onBeforeRouteLeave, useRoute } from 'vue-router'
import { ApiError, api, errorText, fmtDate, type Form, type FormItem, type Side } from '../api'
import RatingInput from '../components/RatingInput.vue'
import { scaleLabels } from '../store'

// One form for both sides: the employee's self-evaluation and the manager's evaluation of the same questions.
const route = useRoute()
const id = computed(() => Number(route.params.id))
const side = computed(() => route.params.side as Side)

const form = ref<Form | null>(null)
const error = ref('')
const saveState = ref<'idle' | 'pending' | 'saving' | 'saved' | 'error'>('idle')
const dirty = new Map<string, FormItem>()
let timer: number | undefined
const confirmOpen = ref(false)
const submitting = ref(false)
const missing = ref<string[]>([])
const justSubmitted = ref(false)

async function load() {
  error.value = ''
  try {
    form.value = await api.form(id.value, side.value)
  } catch (e) {
    error.value = errorText(e)
  }
}
onMounted(load)
watch(() => route.fullPath, load)

const isSelf = computed(() => side.value === 'self')
const r = computed(() => form.value?.review)
const title = computed(() => (isSelf.value ? 'Mon autoévaluation' : `Évaluation de ${r.value?.employee.displayName ?? ''}`))
const deadline = computed(() => (isSelf.value ? r.value?.selfDeadline : r.value?.managerDeadline) ?? null)

function answered(i: FormItem) {
  return i.kind === 'Rating' ? i.rating != null : i.text.trim().length > 0
}
const progress = computed(() => {
  const items = form.value?.sections.flatMap((s) => s.items).filter((i) => i.required) ?? []
  return { done: items.filter(answered).length, total: items.length }
})
const sectionProgress = (items: FormItem[]) => {
  const req = items.filter((i) => i.required)
  return `${req.filter(answered).length}/${req.length}`
}

// ---- autosave: every change is queued and sent shortly after, in one request.
function changed(item: FormItem, delay = 800) {
  dirty.set(item.key, item)
  missing.value = missing.value.filter((m) => m !== item.label)
  saveState.value = 'pending'
  window.clearTimeout(timer)
  timer = window.setTimeout(flush, delay)
}

async function flush() {
  window.clearTimeout(timer)
  if (dirty.size === 0) return
  const batch = [...dirty.values()].map((i) => ({ key: i.key, rating: i.rating, text: i.text }))
  dirty.clear()
  saveState.value = 'saving'
  try {
    await api.saveAnswers(id.value, side.value, batch)
    saveState.value = dirty.size ? 'pending' : 'saved'
  } catch (e) {
    saveState.value = 'error'
    error.value = errorText(e)
  }
}

function setRating(item: FormItem, v: number | null) {
  item.rating = v
  changed(item, 150)
}

onBeforeRouteLeave(async () => {
  await flush()
})
function beforeUnload(e: BeforeUnloadEvent) {
  if (dirty.size > 0 || saveState.value === 'saving') e.preventDefault()
}
onMounted(() => window.addEventListener('beforeunload', beforeUnload))
onBeforeUnmount(() => window.removeEventListener('beforeunload', beforeUnload))

async function openSubmit() {
  await flush()
  const items = form.value?.sections.flatMap((s) => s.items) ?? []
  missing.value = items.filter((i) => i.required && !answered(i)).map((i) => i.label)
  if (missing.value.length) {
    document.querySelector('.item-card.missing')?.scrollIntoView({ behavior: 'smooth', block: 'center' })
    return
  }
  confirmOpen.value = true
}

async function submit() {
  submitting.value = true
  try {
    await api.submit(id.value, side.value)
    confirmOpen.value = false
    justSubmitted.value = true
    await load()
    window.scrollTo({ top: 0 })
  } catch (e) {
    confirmOpen.value = false
    if (e instanceof ApiError && e.details?.missing) missing.value = e.details.missing
    error.value = errorText(e)
  } finally {
    submitting.value = false
  }
}

const saveLabel = computed(
  () =>
    ({
      idle: '',
      pending: 'Modifications en attente…',
      saving: 'Enregistrement…',
      saved: 'Enregistré',
      error: "Erreur d'enregistrement",
    })[saveState.value],
)
</script>

<template>
  <div class="page">
    <div v-if="error" class="banner danger">{{ error }}</div>
    <div v-if="!form && !error" class="empty"><span class="spinner" /></div>

    <template v-if="form && r">
      <div class="page-head">
        <div>
          <RouterLink :to="isSelf ? '/' : '/team'" class="small back-link">← {{ isSelf ? 'Mon entretien' : 'Mon équipe' }}</RouterLink>
          <h1>{{ title }}</h1>
          <p>
            {{ r.campaignTitle }}
            <template v-if="isSelf"> · Manager : {{ r.manager.displayName }}</template>
            <template v-else> · {{ r.employee.title }}</template>
          </p>
        </div>
        <div v-if="form.editable" class="row">
          <span class="small muted save-state" :class="saveState" aria-live="polite">{{ saveLabel }}</span>
          <button class="btn primary" @click="openSubmit">Soumettre</button>
        </div>
      </div>

      <div v-if="justSubmitted" class="banner ok">
        <span>
          <strong>Évaluation soumise.</strong>
          {{ isSelf ? `Elle sera présentée à ${r.manager.displayName} au début de l'entretien.` : "Vous pourrez démarrer l'entretien dès que l'autoévaluation sera soumise." }}
        </span>
      </div>
      <div v-else-if="!form.editable" class="banner info">
        <span v-if="(isSelf ? r.selfStatus : r.managerStatus) === 'Submitted'">
          Évaluation soumise le {{ fmtDate(isSelf ? r.selfSubmittedAt : r.managerSubmittedAt) }} : elle n'est plus modifiable.
          <template v-if="r.meetingStatus === 'NotStarted'">Si vous devez la corriger, demandez aux RH de la rouvrir.</template>
        </span>
        <span v-else>Cette évaluation est en lecture seule.</span>
      </div>
      <div v-else class="banner info">
        <span>
          <template v-if="isSelf">
            Vos réponses sont enregistrées automatiquement. Votre manager ne les verra qu'au début de l'entretien, et vous découvrirez
            les siennes au même moment.
          </template>
          <template v-else>
            Vos réponses sont enregistrées automatiquement. Vous découvrirez l'autoévaluation de {{ r.employee.displayName.split(' ')[0] }}
            au début de l'entretien : évaluez d'abord avec votre propre regard.
          </template>
          <template v-if="deadline"> À soumettre avant le {{ fmtDate(deadline) }}.</template>
        </span>
      </div>

      <div class="form-layout">
        <aside class="form-nav no-print">
          <div class="card stack" style="gap: 10px">
            <div>
              <div class="spread small"><span class="muted">Questions obligatoires</span><strong class="num">{{ progress.done }}/{{ progress.total }}</strong></div>
              <div class="progress"><span :style="{ width: progress.total ? (100 * progress.done) / progress.total + '%' : '0' }" /></div>
            </div>
            <nav class="section-links">
              <a v-for="s in form.sections" :key="s.key" :href="`#section-${s.key}`" class="section-link">
                <span class="grow">{{ s.title }}</span>
                <span class="small muted num">{{ sectionProgress(s.items) }}</span>
              </a>
            </nav>
          </div>
        </aside>

        <div class="stack" style="gap: 22px">
          <div v-if="missing.length" class="banner warn">
            <span><strong>Il reste {{ missing.length }} question{{ missing.length > 1 ? 's' : '' }} sans réponse :</strong> {{ missing.join(', ') }}.</span>
          </div>

          <section v-for="s in form.sections" :id="`section-${s.key}`" :key="s.key" class="stack section">
            <div>
              <h2 class="section-title">{{ s.title }}</h2>
              <p class="muted small">{{ s.intro }}</p>
            </div>

            <div v-for="item in s.items" :key="item.key" class="card item-card" :class="{ missing: missing.includes(item.label) }">
              <div class="stack" style="gap: 10px">
                <div>
                  <div class="item-label">
                    {{ item.question }}
                    <span v-if="!item.required" class="chip">Facultatif</span>
                  </div>
                  <p v-if="item.help" class="small muted">{{ item.help }}</p>
                </div>

                <template v-if="item.kind === 'Rating'">
                  <RatingInput
                    :model-value="item.rating"
                    :labels="scaleLabels(item.scale)"
                    :disabled="!form.editable"
                    :name="item.label"
                    :tone="isSelf ? 'self' : 'manager'"
                    @update:model-value="setRating(item, $event)"
                  />
                  <textarea
                    v-if="form.editable || item.text"
                    v-model="item.text"
                    rows="2"
                    :readonly="!form.editable"
                    placeholder="Exemples, commentaire (facultatif)"
                    :aria-label="`Commentaire : ${item.label}`"
                    @input="changed(item)"
                    @blur="flush"
                  />
                </template>
                <textarea
                  v-else
                  v-model="item.text"
                  rows="4"
                  :readonly="!form.editable"
                  :aria-label="item.question"
                  @input="changed(item)"
                  @blur="flush"
                />
              </div>
            </div>
          </section>

          <div v-if="form.editable" class="card spread">
            <span class="muted small">Après soumission, l'évaluation n'est plus modifiable.</span>
            <button class="btn primary" @click="openSubmit">Soumettre</button>
          </div>
        </div>
      </div>
    </template>

    <div v-if="confirmOpen" class="modal-backdrop" @click.self="confirmOpen = false">
      <div class="modal" role="dialog" aria-modal="true" aria-labelledby="confirm-title">
        <h2 id="confirm-title">Soumettre l'évaluation ?</h2>
        <p>Une fois soumise, elle ne pourra plus être modifiée. Elle restera invisible pour l'autre personne jusqu'au début de l'entretien.</p>
        <div class="row" style="justify-content: flex-end">
          <button class="btn" @click="confirmOpen = false">Relire encore</button>
          <button class="btn primary" :disabled="submitting" @click="submit">Soumettre</button>
        </div>
      </div>
    </div>
  </div>
</template>
