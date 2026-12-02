import { reactive } from 'vue'
import { api, type Me } from './api'

// Shared state: who is logged in, how login works, and the rating scales (labels for 1–4).
export const session = reactive({
  me: null as Me | null,
  authMode: null as 'Dev' | 'Windows' | 'Oidc' | null,
  scales: {} as Record<string, string[]>,
  loaded: false,
  /** The account is authenticated but unknown to the directory (403 on /api/me). */
  accessError: null as string | null,
})

export async function loadSession(): Promise<void> {
  if (!session.authMode) session.authMode = (await api.authConfig()).mode
  try {
    session.me = await api.me()
    session.accessError = null
    if (Object.keys(session.scales).length === 0) {
      const meta = await api.meta()
      session.scales = Object.fromEntries(meta.scales.map((s) => [s.key, s.labels]))
    }
  } catch (e) {
    session.me = null
    if (e instanceof Error && 'status' in e && (e as { status: number }).status === 403) session.accessError = e.message
  } finally {
    session.loaded = true
  }
}

export function scaleLabels(key: string | null): string[] {
  return (key && session.scales[key]) || ['1', '2', '3', '4']
}
