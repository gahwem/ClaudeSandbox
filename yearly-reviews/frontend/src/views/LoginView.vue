<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, errorText, type DevUser } from '../api'
import { loadSession, session } from '../store'

// Development only: choose who to be. In production, Windows or Entra ID authentication replaces this screen.
const route = useRoute()
const router = useRouter()
const users = ref<DevUser[]>([])
const error = ref('')
const busy = ref('')

onMounted(async () => {
  if (session.authMode !== 'Dev') return router.replace('/')
  try {
    users.value = await api.devUsers()
  } catch (e) {
    error.value = errorText(e)
  }
})

const groups = computed(() => {
  const map = new Map<string, DevUser[]>()
  for (const u of users.value) {
    if (!map.has(u.department)) map.set(u.department, [])
    map.get(u.department)!.push(u)
  }
  return [...map.entries()]
})

async function pick(u: DevUser) {
  busy.value = u.login
  try {
    await api.devLogin(u.login)
    session.loaded = false
    await loadSession()
    const redirect = typeof route.query.redirect === 'string' && route.query.redirect.startsWith('/') ? route.query.redirect : '/'
    router.replace(redirect)
  } catch (e) {
    error.value = errorText(e)
  } finally {
    busy.value = ''
  }
}
</script>

<template>
  <div class="login-page">
    <div class="login-card card">
      <div class="stack">
        <h1>Entretiens annuels</h1>
        <p class="muted">
          Mode démonstration : choisissez la personne avec laquelle vous connecter. Les rôles (collaborateur, manager, RH) viennent
          de l'annuaire fictif, comme ils viendront d'Active Directory en production.
        </p>
        <p class="small muted">
          Suggestions : <strong>Marc Favre</strong> (manager, entretien de Luca prêt à démarrer), <strong>Luca Gerber</strong> (collaborateur),
          <strong>Thomas Bonvin</strong> (autoévaluation en cours), <strong>Nadia Berset</strong> (RH).
        </p>
      </div>
      <div v-if="error" class="banner danger">{{ error }}</div>
      <div v-for="[dept, people] in groups" :key="dept" class="stack" style="gap: 6px">
        <h3>{{ dept }}</h3>
        <div class="user-grid">
          <button v-for="u in people" :key="u.login" class="user-pick" :disabled="!!busy" @click="pick(u)">
            <span class="grow">
              <strong>{{ u.displayName }}</strong>
              <span class="small muted">{{ u.title }}</span>
            </span>
            <span class="row" style="gap: 4px">
              <span v-if="u.isManager" class="chip accent">Manager</span>
              <span v-if="u.isHr" class="chip ok">RH</span>
              <span v-if="busy === u.login" class="spinner" />
            </span>
          </button>
        </div>
      </div>
    </div>
  </div>
</template>
