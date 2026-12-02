<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  api,
  campaignStatusLabel,
  errorText,
  fmtDate,
  fmtShort,
  nextStep,
  type CampaignStatus,
  type DirectoryPerson,
  type HrCampaign,
  type ReviewHeader,
} from '../api'
import StatusChip from '../components/StatusChip.vue'

// HR: run campaigns, follow progress for everyone, unblock reviews, check the org chart synced from AD.
// HR sees statuses for every review, but the contents only once a meeting is completed.
const route = useRoute()
const router = useRouter()
const tab = ref<'campaigns' | 'directory'>('campaigns')
const campaigns = ref<HrCampaign[] | null>(null)
const reviews = ref<ReviewHeader[] | null>(null)
const error = ref('')
const notice = ref('')
const filter = ref('')
const busy = ref(false)

const selectedId = computed(() => (route.params.campaignId ? Number(route.params.campaignId) : campaigns.value?.[0]?.id ?? null))
const selected = computed(() => campaigns.value?.find((c) => c.id === selectedId.value) ?? null)

async function loadCampaigns() {
  try {
    campaigns.value = await api.hrCampaigns()
  } catch (e) {
    error.value = errorText(e)
  }
}
async function loadReviews() {
  reviews.value = null
  if (selectedId.value == null) return
  try {
    reviews.value = await api.campaignReviews(selectedId.value)
  } catch (e) {
    error.value = errorText(e)
  }
}
onMounted(async () => {
  await loadCampaigns()
  await loadReviews()
})
watch(selectedId, loadReviews)

const filtered = computed(() => {
  const q = filter.value.trim().toLowerCase()
  const list = reviews.value ?? []
  return q ? list.filter((r) => `${r.employee.displayName} ${r.manager.displayName} ${r.employee.department}`.toLowerCase().includes(q)) : list
})

const pct = (n: number, total: number) => (total ? Math.round((100 * n) / total) : 0)

async function setStatus(status: CampaignStatus) {
  if (!selected.value) return
  busy.value = true
  try {
    await api.setCampaignStatus(selected.value.id, status)
    await loadCampaigns()
    await loadReviews()
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

async function addMissing() {
  if (!selected.value) return
  busy.value = true
  try {
    const res = await api.addMissingReviews(selected.value.id)
    notice.value = res.added ? `${res.added} entretien(s) ajouté(s) pour les nouveaux arrivants.` : 'Aucun nouvel arrivant à ajouter.'
    await loadCampaigns()
    await loadReviews()
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

const reopenLabels = { self: "l'autoévaluation", manager: "l'évaluation du manager", meeting: "l'entretien (les signatures seront effacées)" }
async function reopen(r: ReviewHeader, target: 'self' | 'manager' | 'meeting') {
  if (!window.confirm(`Rouvrir ${reopenLabels[target]} de ${r.employee.displayName} ?`)) return
  try {
    await api.reopenAsHr(r.id, target)
    notice.value = `${r.employee.displayName} : ${reopenLabels[target].replace(/ \(.*/, '')} rouverte.`
    await loadReviews()
    await loadCampaigns()
  } catch (e) {
    error.value = errorText(e)
  }
}

// ---- new campaign
const creating = ref(false)
const year = new Date().getFullYear()
const draft = ref({ year, title: '', selfDeadline: `${year}-12-15`, managerDeadline: `${year}-12-22`, meetingDeadline: `${year + 1}-01-31` })
async function createCampaign() {
  busy.value = true
  try {
    const res = await api.createCampaign(draft.value)
    creating.value = false
    notice.value = `Campagne créée en brouillon avec ${res.reviews} entretien(s). Ouvrez-la quand vous êtes prêt·e.`
    await loadCampaigns()
    router.push(`/hr/${res.id}`)
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}

// ---- directory
const directory = ref<{ source: string; lastSync: string | null; people: DirectoryPerson[] } | null>(null)
async function loadDirectory() {
  try {
    directory.value = await api.directory()
  } catch (e) {
    error.value = errorText(e)
  }
}
watch(tab, (t) => t === 'directory' && !directory.value && loadDirectory())
async function sync() {
  busy.value = true
  try {
    const res = await api.syncDirectory()
    notice.value = `Synchronisation depuis ${res.source} : ${res.added} ajout(s), ${res.updated} mise(s) à jour, ${res.deactivated} désactivation(s). ${res.withoutManager} personne(s) sans manager.`
    await loadDirectory()
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Ressources humaines</h1>
        <p>Campagnes d'entretiens et suivi de l'avancement. Le contenu d'un entretien n'est visible qu'une fois celui-ci terminé.</p>
      </div>
      <div class="row">
        <div class="tabs" role="tablist">
          <button role="tab" :aria-selected="tab === 'campaigns'" :class="{ active: tab === 'campaigns' }" @click="tab = 'campaigns'">Campagnes</button>
          <button role="tab" :aria-selected="tab === 'directory'" :class="{ active: tab === 'directory' }" @click="tab = 'directory'">Annuaire</button>
        </div>
      </div>
    </div>

    <div v-if="error" class="banner danger"><span class="grow">{{ error }}</span><button class="btn ghost sm" @click="error = ''">Fermer</button></div>
    <div v-if="notice" class="banner ok"><span class="grow">{{ notice }}</span><button class="btn ghost sm" @click="notice = ''">Fermer</button></div>

    <template v-if="tab === 'campaigns'">
      <div class="row">
        <RouterLink v-for="c in campaigns ?? []" :key="c.id" :to="`/hr/${c.id}`" class="btn" :class="{ primary: c.id === selectedId }">
          {{ c.year }} <span class="small">· {{ campaignStatusLabel[c.status] }}</span>
        </RouterLink>
        <button class="btn ghost" @click="creating = true">+ Nouvelle campagne</button>
      </div>

      <div v-if="campaigns && !campaigns.length" class="card empty">Aucune campagne. Créez la première pour générer les entretiens à partir de l'annuaire.</div>

      <template v-if="selected">
        <div class="card stack">
          <div class="spread">
            <div>
              <h2>{{ selected.title }}</h2>
              <p class="small muted">
                Autoévaluations : {{ fmtDate(selected.selfDeadline) }} · Évaluations manager : {{ fmtDate(selected.managerDeadline) }} · Entretiens : {{ fmtDate(selected.meetingDeadline) }}
              </p>
            </div>
            <div class="row">
              <span class="chip" :class="{ ok: selected.status === 'Open' }">{{ campaignStatusLabel[selected.status] }}</span>
              <button v-if="selected.status !== 'Closed'" class="btn sm" :disabled="busy" @click="addMissing">Ajouter les nouveaux arrivants</button>
              <button v-if="selected.status !== 'Open'" class="btn sm primary" :disabled="busy" @click="setStatus('Open')">Ouvrir la campagne</button>
              <button v-else class="btn sm" :disabled="busy" @click="setStatus('Closed')">Clôturer</button>
            </div>
          </div>
          <div v-if="selected.progress" class="progress-grid">
            <div v-for="p in [
              { label: 'Autoévaluations', n: selected.progress.selfSubmitted },
              { label: 'Évaluations manager', n: selected.progress.managerSubmitted },
              { label: 'Entretiens terminés', n: selected.progress.meetingsDone },
              { label: 'Signés', n: selected.progress.signed },
            ]" :key="p.label" class="stack" style="gap: 4px">
              <div class="spread small"><span class="muted">{{ p.label }}</span><strong class="num">{{ p.n }}/{{ selected.progress.total }}</strong></div>
              <div class="progress"><span :style="{ width: pct(p.n, selected.progress.total) + '%' }" /></div>
            </div>
          </div>
        </div>

        <div class="card flush">
          <div class="card-head">
            <h2>Entretiens</h2>
            <input v-model="filter" type="search" placeholder="Filtrer par nom, manager, service" style="max-width: 280px" aria-label="Filtrer" />
          </div>
          <div v-if="!reviews" class="empty"><span class="spinner" /></div>
          <div v-else class="table-wrap">
            <table>
              <thead>
                <tr><th>Collaborateur</th><th>Manager</th><th>Autoéval.</th><th>Éval. manager</th><th>Entretien</th><th>État</th><th /></tr>
              </thead>
              <tbody>
                <tr v-for="r in filtered" :key="r.id">
                  <td><strong>{{ r.employee.displayName }}</strong><div class="small muted">{{ r.employee.department }}</div></td>
                  <td>{{ r.manager.displayName }}</td>
                  <td><StatusChip :form="r.selfStatus" /></td>
                  <td><StatusChip :form="r.managerStatus" /></td>
                  <td><StatusChip :meeting="r.meetingStatus" /><div v-if="r.meetingCompletedAt" class="small muted">{{ fmtShort(r.meetingCompletedAt) }}</div></td>
                  <td class="small" :class="{ muted: nextStep(r).tone !== 'todo' }">{{ nextStep(r).text }}</td>
                  <td class="actions">
                    <RouterLink v-if="r.permissions.canViewMeeting" :to="`/reviews/${r.id}/meeting`" class="btn sm">Synthèse</RouterLink>
                    <template v-if="r.permissions.canReopenAsHr">
                      <button v-if="r.selfStatus === 'Submitted' && r.meetingStatus === 'NotStarted'" class="btn sm ghost" @click="reopen(r, 'self')">Rouvrir autoéval.</button>
                      <button v-if="r.managerStatus === 'Submitted' && r.meetingStatus === 'NotStarted'" class="btn sm ghost" @click="reopen(r, 'manager')">Rouvrir éval. manager</button>
                      <button v-if="r.meetingStatus === 'Completed'" class="btn sm ghost" @click="reopen(r, 'meeting')">Rouvrir l'entretien</button>
                    </template>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </template>
    </template>

    <template v-else>
      <div class="card stack">
        <div class="spread">
          <div>
            <h2>Annuaire synchronisé</h2>
            <p class="small muted" v-if="directory">Source : {{ directory.source }} · dernière synchronisation {{ directory.lastSync ? fmtDate(directory.lastSync) : 'jamais' }}</p>
          </div>
          <button class="btn" :disabled="busy" @click="sync">Synchroniser maintenant</button>
        </div>
        <p class="small muted">
          Les personnes, leurs managers et le groupe RH viennent d'Active Directory (attribut <code>manager</code>). Pour corriger un rattachement,
          modifiez-le dans AD puis synchronisez. Les entretiens déjà créés gardent le manager au moment de leur création.
        </p>
      </div>
      <div class="card flush">
        <div v-if="!directory" class="empty"><span class="spinner" /></div>
        <div v-else class="table-wrap">
          <table>
            <thead><tr><th>Nom</th><th>Identifiant</th><th>Service</th><th>Manager</th><th /></tr></thead>
            <tbody>
              <tr v-for="p in directory.people" :key="p.id" :class="{ inactive: !p.isActive }">
                <td><strong>{{ p.displayName }}</strong><div class="small muted">{{ p.title }}</div></td>
                <td class="small">{{ p.login }}</td>
                <td>{{ p.department }}</td>
                <td>{{ p.manager ?? '—' }}</td>
                <td class="row" style="gap: 4px">
                  <span v-if="p.isHr" class="chip ok">RH</span>
                  <span v-if="!p.isActive" class="chip">Inactif</span>
                  <span v-if="p.isActive && !p.manager" class="chip soon">Sans manager</span>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </template>

    <div v-if="creating" class="modal-backdrop" @click.self="creating = false">
      <form class="modal" role="dialog" aria-modal="true" aria-labelledby="new-title" @submit.prevent="createCampaign">
        <h2 id="new-title">Nouvelle campagne</h2>
        <p class="small muted">Un entretien est créé pour chaque personne active ayant un manager dans l'annuaire. La campagne démarre en brouillon : personne ne la voit avant son ouverture.</p>
        <div class="grid-2">
          <label class="field">Année<input v-model.number="draft.year" type="number" min="2000" max="2100" required /></label>
          <label class="field">Titre<input v-model="draft.title" type="text" :placeholder="`Entretiens annuels ${draft.year}`" /></label>
          <label class="field">Fin des autoévaluations<input v-model="draft.selfDeadline" type="date" required /></label>
          <label class="field">Fin des évaluations manager<input v-model="draft.managerDeadline" type="date" required /></label>
          <label class="field">Fin des entretiens<input v-model="draft.meetingDeadline" type="date" required /></label>
        </div>
        <div class="row" style="justify-content: flex-end">
          <button type="button" class="btn" @click="creating = false">Annuler</button>
          <button type="submit" class="btn primary" :disabled="busy">Créer</button>
        </div>
      </form>
    </div>
  </div>
</template>
