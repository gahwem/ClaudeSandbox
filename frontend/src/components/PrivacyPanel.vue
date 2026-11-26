<script setup lang="ts">
import { ref, watch } from 'vue'
import { api, type PrivacyInfo, type AuditEntry } from '../api'
import TokenText from './TokenText.vue'

// "What the AI saw": shown next to every AI result. With `info` (fresh result) it also shows the local
// placeholder table; with only `auditId` (older result) it loads the stored outbound text.
const props = defineProps<{ info?: PrivacyInfo | null; auditId?: number | null; startOpen?: boolean }>()

const open = ref(props.startOpen ?? false)
const entry = ref<AuditEntry | null>(null)

watch(
  () => [open.value, props.auditId, props.info] as const,
  async ([isOpen, auditId, info]) => {
    entry.value = null
    if (isOpen && !info && auditId) {
      try { entry.value = await api.auditEntry(auditId) } catch { /* audit entry may have been removed */ }
    }
  },
  { immediate: true },
)
</script>

<template>
  <div v-if="info || auditId" class="card flush">
    <button class="head" @click="open = !open" :aria-expanded="open">
      <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6zM9 12l2 2 4-4" />
      </svg>
      <span class="grow">
        <strong>What the AI saw</strong>
        <span class="muted small" v-if="info">
          · {{ info.replacements.length }} identifier{{ info.replacements.length === 1 ? '' : 's' }} replaced ·
          {{ info.leftDevice ? 'sent to ' + info.model : 'processed on this computer (offline demo)' }}
        </span>
      </span>
      <span class="muted small">{{ open ? 'Hide' : 'Show' }}</span>
    </button>

    <div v-if="open" class="card-body stack">
      <template v-if="info">
        <div v-if="info.unknownTokens.length" class="banner warn small">
          The answer contained placeholders with no known value ({{ info.unknownTokens.join(', ') }}). Check the text before using it.
        </div>
        <div class="codebox"><TokenText :text="info.outbound" /></div>
        <div v-if="info.replacements.length">
          <h3 style="margin-bottom: 6px">Placeholder table – kept on this computer only</h3>
          <table class="small">
            <tbody>
              <tr v-for="r in info.replacements" :key="r.token">
                <td style="padding-left: 0; width: 1%"><span class="token">{{ r.token }}</span></td>
                <td>{{ r.original }}</td>
                <td class="muted" style="text-align: right">{{ r.type.toLowerCase() }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>
      <template v-else-if="entry">
        <p class="muted small">
          Stored copy of the outbound text from the audit log (entry #{{ entry.id }}). The placeholder table is never stored, so it is only
          visible right after a request.
        </p>
        <div class="codebox"><TokenText :text="entry.outboundText ?? ''" /></div>
      </template>
      <p v-else class="muted small">Loading…</p>
    </div>
  </div>
</template>

<style scoped>
.head {
  display: flex; align-items: center; gap: 10px; width: 100%; padding: 10px 16px; background: transparent; border: 0; font: inherit; color: inherit;
  cursor: pointer; text-align: left;
}
.head svg { color: var(--accent); flex: none; }
.card-body { border-top: 1px solid var(--line); }
</style>
