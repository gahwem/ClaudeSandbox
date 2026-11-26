<script setup lang="ts">
import { computed, onMounted, watch } from 'vue'
import { useRoute } from 'vue-router'
import { appState, refreshAppState } from './store'

const route = useRoute()
onMounted(refreshAppState)
watch(() => route.fullPath, refreshAppState)

const remote = computed(() => appState.settings?.aiProvider === 'claude')
const nav = computed(() => [
  { to: '/', label: 'Today', icon: 'M3 12l9-8 9 8M5 10v10h14V10' },
  { to: '/inbox', label: 'Inbox', icon: 'M3 13h5l1 3h6l1-3h5M5 5h14l2 8v6H3v-6z', count: appState.untriaged },
  { to: '/tasks', label: 'Tasks', icon: 'M9 6h11M9 12h11M9 18h11M4 6l1 1 2-2M4 12l1 1 2-2M4 18l1 1 2-2', count: appState.openTasks },
  { to: '/letters', label: 'Letters', icon: 'M6 3h9l4 4v14H6zM14 3v5h5M9 13h7M9 17h7' },
  { to: '/assistant', label: 'Assistant', icon: 'M4 5h16v11H9l-5 4z' },
  { to: '/patients', label: 'Patients', icon: 'M16 19v-1a4 4 0 00-4-4H7a4 4 0 00-4 4v1M9.5 10a3.5 3.5 0 100-7 3.5 3.5 0 000 7M21 19v-1a4 4 0 00-3-3.9M15.5 3.2a3.5 3.5 0 010 6.6' },
  { to: '/privacy', label: 'Privacy', icon: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6zM9 12l2 2 4-4' },
  { to: '/settings', label: 'Settings', icon: 'M4 7h10M18 7h2M4 17h2M10 17h10M16 5v4M8 15v4' },
])
const isActive = (to: string) => (to === '/' ? route.path === '/' : route.path.startsWith(to))
</script>

<template>
  <div class="shell">
    <aside class="sidebar">
      <div class="brand">
        <span class="brand-mark" aria-hidden="true">
          <svg viewBox="0 0 24 24" width="16" height="16"><path d="M12 5v14M5 12h14" stroke="currentColor" stroke-width="3.2" stroke-linecap="round" /></svg>
        </span>
        <div>
          <div class="brand-name">PracticeMate</div>
          <div class="brand-sub">{{ appState.settings?.practiceName || 'Admin assistant' }}</div>
        </div>
      </div>

      <nav>
        <RouterLink v-for="item in nav" :key="item.to" :to="item.to" class="nav-item" :class="{ active: isActive(item.to) }">
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
            <path :d="item.icon" />
          </svg>
          <span>{{ item.label }}</span>
          <span v-if="item.count" class="nav-count">{{ item.count }}</span>
        </RouterLink>
      </nav>

      <RouterLink to="/privacy" class="privacy-chip" :class="{ remote }">
        <span class="dot" />
        <span v-if="!appState.settings">Checking AI provider…</span>
        <span v-else-if="remote"><strong>Claude API</strong><span class="sub">Only anonymised text leaves this computer</span></span>
        <span v-else><strong>Offline demo</strong><span class="sub">Nothing leaves this computer</span></span>
      </RouterLink>
    </aside>

    <main class="main">
      <div v-if="appState.serverDown" class="banner danger">
        Cannot reach the local PracticeMate server on this computer. Start the backend and reload this page.
      </div>
      <RouterView />
    </main>
  </div>
</template>
