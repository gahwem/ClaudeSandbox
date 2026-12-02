<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api, errorText, fmtDate, type Home } from '../api'
import ReviewSteps from '../components/ReviewSteps.vue'
import { session } from '../store'

const home = ref<Home | null>(null)
const error = ref('')

onMounted(async () => {
  try {
    home.value = await api.home()
  } catch (e) {
    error.value = errorText(e)
  }
})

const firstName = computed(() => session.me?.displayName.split(' ')[0] ?? '')
const review = computed(() => home.value?.myReview ?? null)

const action = computed(() => {
  const r = review.value
  if (!r) return null
  const p = r.permissions
  if (p.canEditSelf)
    return {
      title: r.selfStatus === 'NotStarted' ? 'Votre autoévaluation vous attend' : 'Votre autoévaluation est en cours',
      text: `Prenez le temps d'y réfléchir : vos réponses sont enregistrées automatiquement et ne seront visibles par ${r.manager.displayName} qu'au moment de l'entretien.`,
      to: `/reviews/${r.id}/self`,
      label: r.selfStatus === 'NotStarted' ? "Commencer l'autoévaluation" : "Continuer l'autoévaluation",
      primary: true,
    }
  if (r.meetingStatus === 'NotStarted')
    return {
      title: 'Autoévaluation soumise',
      text:
        r.managerStatus === 'Submitted'
          ? `${r.manager.displayName} a également terminé son évaluation. Vous pouvez convenir d'une date pour l'entretien.`
          : `${r.manager.displayName} prépare son évaluation de son côté. Les deux regards seront comparés pendant l'entretien.`,
      to: `/reviews/${r.id}/self`,
      label: 'Relire mes réponses',
      primary: false,
    }
  if (r.meetingStatus === 'InProgress')
    return {
      title: 'Entretien en cours',
      text: "Suivez la discussion en direct : vous voyez la comparaison des deux évaluations et les notes prises par votre manager.",
      to: `/reviews/${r.id}/meeting`,
      label: "Suivre l'entretien",
      primary: true,
    }
  return {
    title: p.canSign ? 'Entretien terminé : votre signature est attendue' : 'Entretien terminé',
    text: p.canSign
      ? 'Relisez la synthèse et les objectifs convenus, ajoutez si vous le souhaitez un commentaire, puis signez.'
      : 'La synthèse et vos objectifs pour l’année prochaine sont disponibles.',
    to: `/reviews/${r.id}/meeting`,
    label: p.canSign ? 'Relire et signer' : 'Voir la synthèse',
    primary: p.canSign,
  }
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Bonjour {{ firstName }}</h1>
        <p v-if="home?.campaign">{{ home.campaign.title }}</p>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>
    <div v-else-if="!home" class="empty"><span class="spinner" /></div>

    <div v-else-if="!home.campaign" class="card empty">Aucune campagne d'entretiens n'est ouverte pour le moment.</div>

    <template v-else>
      <section v-if="review && action" class="card stack hero">
        <ReviewSteps :review="review" />
        <div class="spread hero-body">
          <div class="stack" style="gap: 4px">
            <h2>{{ action.title }}</h2>
            <p class="muted">{{ action.text }}</p>
          </div>
          <RouterLink :to="action.to" class="btn" :class="{ primary: action.primary }">{{ action.label }}</RouterLink>
        </div>
        <dl class="kv small">
          <dt>Manager</dt>
          <dd>{{ review.manager.displayName }} · {{ review.manager.title }}</dd>
          <dt>Autoévaluation à rendre</dt>
          <dd>avant le {{ fmtDate(review.selfDeadline) }}</dd>
          <dt>Entretien</dt>
          <dd>avant le {{ fmtDate(review.meetingDeadline) }}</dd>
        </dl>
      </section>

      <section v-else class="card stack">
        <h2>Pas d'entretien pour vous dans cette campagne</h2>
        <p class="muted">Aucun manager n'est indiqué pour vous dans l'annuaire. Si c'est une erreur, contactez les ressources humaines.</p>
      </section>

      <section v-if="home.team" class="card stack">
        <div class="spread">
          <h2>Mon équipe</h2>
          <RouterLink to="/team" class="btn">Voir l'équipe</RouterLink>
        </div>
        <div class="grid-4">
          <div class="stat"><span class="value">{{ home.team.selfSubmitted }}/{{ home.team.total }}</span><span class="label">autoévaluations reçues</span></div>
          <div class="stat"><span class="value">{{ home.team.managerSubmitted }}/{{ home.team.total }}</span><span class="label">évaluations faites par vous</span></div>
          <div class="stat"><span class="value">{{ home.team.meetingsDone }}/{{ home.team.total }}</span><span class="label">entretiens menés</span></div>
          <div class="stat"><span class="value">{{ home.team.signed }}/{{ home.team.total }}</span><span class="label">entretiens signés</span></div>
        </div>
      </section>

      <section class="card stack how">
        <h2>Comment ça se passe ?</h2>
        <ol class="how-list">
          <li><strong>Autoévaluation.</strong> Chaque personne évalue son année : objectifs, compétences, conditions de travail, envies d'évolution.</li>
          <li><strong>Évaluation du manager.</strong> En parallèle, le manager répond aux mêmes questions. Aucun des deux ne voit les réponses de l'autre avant l'entretien.</li>
          <li><strong>Entretien.</strong> Les deux regards sont mis côte à côte. Les écarts les plus importants sont abordés en premier, avec des questions ouvertes pour comprendre plutôt que juger.</li>
          <li><strong>Signatures.</strong> La synthèse et les objectifs de l'année prochaine sont relus et signés par les deux.</li>
        </ol>
      </section>
    </template>
  </div>
</template>
