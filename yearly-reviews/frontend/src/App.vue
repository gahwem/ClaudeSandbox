<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from './api'
import { session } from './store'

const route = useRoute()
const router = useRouter()

const nav = computed(() => {
  const me = session.me
  if (!me) return []
  return [
    { to: '/', label: 'Mon entretien', icon: 'M12 12a4 4 0 100-8 4 4 0 000 8zM4 21v-1a6 6 0 016-6h4a6 6 0 016 6v1' },
    ...(me.isManager ? [{ to: '/team', label: 'Mon équipe', icon: 'M16 19v-1a4 4 0 00-4-4H7a4 4 0 00-4 4v1M9.5 10a3.5 3.5 0 100-7 3.5 3.5 0 000 7M21 19v-1a4 4 0 00-3-3.9M15.5 3.2a3.5 3.5 0 010 6.6' }] : []),
    ...(me.isHr ? [{ to: '/hr', label: 'Ressources humaines', icon: 'M4 20V10M10 20V4M16 20v-7M22 20H2' }] : []),
  ]
})

function isActive(to: string) {
  if (to === '/') return route.path === '/' || (route.name === 'form' && route.params.side === 'self')
  if (to === '/team') return route.path.startsWith('/team') || route.name === 'meeting' || (route.name === 'form' && route.params.side === 'manager')
  return route.path.startsWith(to)
}

const initials = computed(() =>
  (session.me?.displayName ?? '')
    .split(' ')
    .map((p) => p[0])
    .join('')
    .slice(0, 2),
)

async function logout() {
  await api.logout()
  session.me = null
  if (session.authMode === 'Dev') router.push('/login')
  else window.location.href = '/'
}
</script>

<template>
  <RouterView v-if="route.meta.bare" />
  <div v-else class="shell">
    <aside class="sidebar">
      <div class="brand">
        <span class="brand-mark" aria-hidden="true">
          <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
            <circle cx="8.5" cy="9" r="3" /><circle cx="15.5" cy="9" r="3" /><path d="M3 19c.8-3 3-4.5 5.5-4.5S13.2 16 14 19M10 19c.8-3 3-4.5 5.5-4.5S20.2 16 21 19" />
          </svg>
        </span>
        <div>
          <div class="brand-name">Entretiens annuels</div>
          <div class="brand-sub">Évaluation et dialogue</div>
        </div>
      </div>

      <nav>
        <RouterLink v-for="item in nav" :key="item.to" :to="item.to" class="nav-item" :class="{ active: isActive(item.to) }">
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
            <path :d="item.icon" />
          </svg>
          <span>{{ item.label }}</span>
        </RouterLink>
      </nav>

      <div v-if="session.me" class="user-chip">
        <span class="avatar" aria-hidden="true">{{ initials }}</span>
        <span class="grow user-text">
          <strong>{{ session.me.displayName }}</strong>
          <span class="sub">{{ session.me.title }}</span>
        </span>
        <button v-if="session.authMode !== 'Windows'" class="btn ghost sm logout" :title="session.authMode === 'Dev' ? 'Changer de personne' : 'Se déconnecter'" @click="logout">
          <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
            <path d="M15 4h4v16h-4M10 8l-4 4 4 4M6 12h10" />
          </svg>
          <span class="sr-only">{{ session.authMode === 'Dev' ? 'Changer de personne' : 'Se déconnecter' }}</span>
        </button>
      </div>
    </aside>

    <main class="main">
      <div v-if="session.authMode === 'Dev'" class="banner warn dev-banner no-print">
        Mode démonstration : connexion sans mot de passe avec l'annuaire fictif. En production, la connexion passe par Active Directory.
      </div>
      <RouterView />
    </main>
  </div>
</template>
