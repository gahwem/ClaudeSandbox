<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, errorText, nextStep, type CampaignRef, type ReviewHeader } from '../api'
import StatusChip from '../components/StatusChip.vue'

const router = useRouter()
const campaign = ref<CampaignRef | null>(null)
const reviews = ref<ReviewHeader[] | null>(null)
const error = ref('')
const starting = ref<ReviewHeader | null>(null)
const busy = ref(false)

async function load() {
  try {
    const data = await api.team()
    campaign.value = data.campaign
    reviews.value = data.reviews
  } catch (e) {
    error.value = errorText(e)
  }
}
onMounted(load)

const counts = computed(() => {
  const list = reviews.value ?? []
  return {
    toEvaluate: list.filter((r) => r.permissions.canEditManager).length,
    ready: list.filter((r) => r.permissions.canStartMeeting).length,
    done: list.filter((r) => r.meetingStatus === 'Completed').length,
  }
})

async function startMeeting() {
  if (!starting.value) return
  busy.value = true
  try {
    await api.startMeeting(starting.value.id)
    router.push(`/reviews/${starting.value.id}/meeting`)
  } catch (e) {
    error.value = errorText(e)
    starting.value = null
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Mon équipe</h1>
        <p v-if="campaign">{{ campaign.title }} · évaluez chaque personne, puis menez l'entretien quand les deux évaluations sont prêtes.</p>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>
    <div v-if="!reviews" class="empty"><span class="spinner" /></div>
    <div v-else-if="reviews.length === 0" class="card empty">Personne à évaluer dans cette campagne.</div>

    <template v-else>
      <div class="grid-3">
        <div class="card stat"><span class="value">{{ counts.toEvaluate }}</span><span class="label">évaluations à faire ou terminer</span></div>
        <div class="card stat"><span class="value">{{ counts.ready }}</span><span class="label">entretiens prêts à démarrer</span></div>
        <div class="card stat"><span class="value">{{ counts.done }}/{{ reviews.length }}</span><span class="label">entretiens terminés</span></div>
      </div>

      <div class="card flush table-wrap">
        <table>
          <thead>
            <tr>
              <th>Collaborateur</th>
              <th>Autoévaluation</th>
              <th>Mon évaluation</th>
              <th>Entretien</th>
              <th>Prochaine étape</th>
              <th class="no-print" />
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in reviews" :key="r.id">
              <td>
                <strong>{{ r.employee.displayName }}</strong>
                <div class="small muted">{{ r.employee.title }}</div>
              </td>
              <td><StatusChip :form="r.selfStatus" /></td>
              <td><StatusChip :form="r.managerStatus" /></td>
              <td><StatusChip :meeting="r.meetingStatus" /></td>
              <td class="small" :class="{ muted: nextStep(r).tone !== 'todo' }">{{ nextStep(r).text }}</td>
              <td class="actions no-print">
                <RouterLink v-if="r.permissions.canEditManager" :to="`/reviews/${r.id}/manager`" class="btn sm" :class="{ primary: r.managerStatus !== 'NotStarted' || r.selfStatus === 'Submitted' }">
                  {{ r.managerStatus === 'NotStarted' ? 'Évaluer' : "Continuer l'évaluation" }}
                </RouterLink>
                <button v-else-if="r.permissions.canStartMeeting" class="btn sm primary" @click="starting = r">Démarrer l'entretien</button>
                <RouterLink v-else-if="r.permissions.canViewMeeting" :to="`/reviews/${r.id}/meeting`" class="btn sm" :class="{ primary: r.meetingStatus === 'InProgress' || r.permissions.canSign }">
                  {{ r.meetingStatus === 'InProgress' ? "Reprendre l'entretien" : r.permissions.canSign ? 'Signer' : 'Synthèse' }}
                </RouterLink>
                <RouterLink v-else :to="`/reviews/${r.id}/manager`" class="btn sm ghost">Relire</RouterLink>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </template>

    <div v-if="starting" class="modal-backdrop" @click.self="starting = null">
      <div class="modal" role="dialog" aria-modal="true" aria-labelledby="start-title">
        <h2 id="start-title">Démarrer l'entretien avec {{ starting.employee.displayName }} ?</h2>
        <p>
          Le mode réunion met côte à côte l'autoévaluation et votre évaluation. À partir de ce moment, {{ starting.employee.displayName.split(' ')[0] }}
          peut aussi voir votre évaluation et suivre l'entretien depuis son poste.
        </p>
        <p class="muted small">Idéalement, démarrez-le au début de la rencontre, en présence de la personne.</p>
        <div class="row" style="justify-content: flex-end">
          <button class="btn" @click="starting = null">Annuler</button>
          <button class="btn primary" :disabled="busy" @click="startMeeting">Démarrer</button>
        </div>
      </div>
    </div>
  </div>
</template>
