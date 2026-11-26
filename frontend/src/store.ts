import { reactive } from 'vue'
import { api, type Settings } from './api'

// Tiny shared state: which AI provider is active (shown permanently in the sidebar) and sidebar counters.
export const appState = reactive({
  settings: null as Settings | null,
  untriaged: 0,
  openTasks: 0,
  serverDown: false,
})

export async function refreshAppState() {
  try {
    const [settings, dashboard] = await Promise.all([api.settings(), api.dashboard()])
    appState.settings = settings
    appState.untriaged = dashboard.inbox.untriaged
    appState.openTasks = dashboard.tasks.open
    appState.serverDown = false
  } catch {
    appState.serverDown = true
  }
}
