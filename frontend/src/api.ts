// Thin typed client for the local backend. Everything goes to the same origin (or the Vite proxy in dev).

export interface PatientRef { id: number; name: string; externalId: string }

export interface SuggestedTask { title: string; assigneeRole: string; dueInDays: number }

export interface InboxMessage {
  id: number
  receivedAt: string
  channel: string
  senderName: string
  senderContact: string
  subject: string
  body: string | null
  preview: string
  status: 'New' | 'Triaged' | 'Done'
  redFlags: string[]
  category: string | null
  urgency: 'routine' | 'soon' | 'urgent' | null
  summary: string | null
  suggestedAction: string | null
  needsClinician: boolean
  draftReply: string | null
  suggestedTasks: SuggestedTask[]
  triagedAt: string | null
  auditId: number | null
  patient: PatientRef | null
}

export interface Replacement { token: string; type: string; original: string }

export interface PrivacyInfo {
  auditId: number
  provider: string
  model: string
  leftDevice: boolean
  outbound: string
  replacements: Replacement[]
  unknownTokens: string[]
}

export interface TaskItem {
  id: number
  title: string
  notes: string
  dueDate: string | null
  assignee: string
  priority: 'Low' | 'Normal' | 'High'
  status: 'Open' | 'InProgress' | 'Done'
  sourceMessageId: number | null
  createdAt: string
  patient: PatientRef | null
}

export interface Letter {
  id: number
  title: string
  templateKey: string
  instructions: string
  body: string | null
  createdAt: string
  updatedAt: string
  auditId: number | null
  patient: PatientRef | null
}

export interface LetterTemplate { key: string; name: string; description: string }

export interface Patient {
  id: number
  externalId: string
  firstName: string
  lastName: string
  name: string
  dateOfBirth: string
  age: number
  sex: string
  phone: string
  email: string
  registeredGp: string
}

export interface Appointment {
  id: number
  start: string
  durationMinutes: number
  clinician: string
  type: string
  status: string
  patient: PatientRef | null
}

export interface PatientDetail extends Patient {
  address: string
  nationalId: string
  lastSyncedAt: string
  appointments: Appointment[]
  messages: { id: number; subject: string; receivedAt: string; status: string; urgency: string | null; channel: string }[]
  tasks: { id: number; title: string; status: string; dueDate: string | null }[]
  letters: { id: number; title: string; updatedAt: string }[]
}

export interface Staff { id: number; name: string; role: string }

export interface AuditEntry {
  id: number
  timestamp: string
  purpose: string
  provider: string
  model: string
  leftDevice: boolean
  blocked: boolean
  blockReason: string | null
  success: boolean
  error: string | null
  replacementCount: number
  entityCounts: Record<string, number>
  inputTokens: number
  outputTokens: number
  durationMs: number
  outboundText: string | null
  inboundText: string | null
  outboundChars: number
}

export interface PreviewResult {
  anonymized: string
  replacements: Replacement[]
  entityCounts: Record<string, number>
  leakCheck: { ok: boolean; problems: string[] }
  roundTripOk: boolean
}

export interface Settings {
  practiceName: string
  aiProvider: 'demo' | 'claude'
  claudeModel: string
  apiKeySource: 'settings' | 'environment' | 'none'
  maskAllDates: boolean
  providers: { key: 'demo' | 'claude'; name: string; remote: boolean; description: string }[]
  models: string[]
}

export interface PmsStatus { connector: string; lastSync: string | null; patients: number; staff: number; appointments: number }

export interface Dashboard {
  practiceName: string
  today: string
  inbox: {
    open: number
    untriaged: number
    urgent: number
    attention: { id: number; subject: string; senderName: string; receivedAt: string; redFlags: string[]; patient: PatientRef | null }[]
  }
  tasks: {
    open: number
    overdue: number
    dueToday: number
    next: { id: number; title: string; dueDate: string; assignee: string; priority: string; patient: PatientRef | null }[]
  }
  appointments: Appointment[]
  privacy: { provider: string; providerIsRemote: boolean; aiCalls: number; identifiersMasked: number; blocked: number }
}

export class ApiError extends Error {
  constructor(message: string, public status: number, public kind?: string, public problems?: string[]) {
    super(message)
  }
}

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  let res: Response
  try {
    res = await fetch(url, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError('Cannot reach the local PracticeMate server. Is the backend running?', 0)
  }
  if (res.status === 204) return undefined as T
  const text = await res.text()
  let data: any = null
  try { data = text ? JSON.parse(text) : null } catch { /* not JSON */ }
  if (!res.ok) {
    throw new ApiError(data?.error ?? `The server answered with an error (${res.status}).`, res.status, data?.kind, data?.problems)
  }
  return data as T
}

const get = <T>(url: string) => request<T>('GET', url)
const post = <T>(url: string, body?: unknown) => request<T>('POST', url, body ?? {})
const put = <T>(url: string, body: unknown) => request<T>('PUT', url, body)
const del = (url: string) => request<void>('DELETE', url)

export const api = {
  dashboard: () => get<Dashboard>('/api/dashboard'),

  inbox: () => get<InboxMessage[]>('/api/inbox'),
  message: (id: number) => get<InboxMessage>(`/api/inbox/${id}`),
  createMessage: (m: { channel: string; senderName: string; senderContact: string; subject: string; body: string }) =>
    post<InboxMessage>('/api/inbox', m),
  updateMessage: (id: number, m: { draftReply?: string; status?: string; patientId?: number; clearPatient?: boolean }) =>
    put<InboxMessage>(`/api/inbox/${id}`, m),
  deleteMessage: (id: number) => del(`/api/inbox/${id}`),
  triage: (id: number) => post<{ message: InboxMessage; privacy: PrivacyInfo }>(`/api/inbox/${id}/triage`),

  tasks: () => get<TaskItem[]>('/api/tasks'),
  createTask: (t: Partial<TaskItem> & { patientId?: number | null; sourceMessageId?: number | null }) => post<TaskItem>('/api/tasks', t),
  updateTask: (id: number, t: Partial<TaskItem> & { clearDueDate?: boolean }) => put<TaskItem>(`/api/tasks/${id}`, t),
  deleteTask: (id: number) => del(`/api/tasks/${id}`),

  letterTemplates: () => get<LetterTemplate[]>('/api/letters/templates'),
  letters: () => get<Letter[]>('/api/letters'),
  letter: (id: number) => get<Letter>(`/api/letters/${id}`),
  draftLetter: (r: { templateKey: string; patientId: number | null; instructions: string; signedBy: string }) =>
    post<{ letter: Letter; privacy: PrivacyInfo }>('/api/letters/draft', r),
  updateLetter: (id: number, l: { title?: string; body?: string }) => put<Letter>(`/api/letters/${id}`, l),
  deleteLetter: (id: number) => del(`/api/letters/${id}`),

  chat: (messages: { role: string; content: string }[], patientId: number | null) =>
    post<{ reply: string; privacy: PrivacyInfo }>('/api/assistant/chat', { messages, patientId }),

  patients: (q = '') => get<Patient[]>(`/api/patients?q=${encodeURIComponent(q)}`),
  patient: (id: number) => get<PatientDetail>(`/api/patients/${id}`),
  staff: () => get<Staff[]>('/api/staff'),
  pmsStatus: () => get<PmsStatus>('/api/pms/status'),
  pmsSync: () => post<{ patients: number; staff: number; appointments: number; syncedAt: string }>('/api/pms/sync'),

  preview: (text: string, patientId: number | null) => post<PreviewResult>('/api/privacy/preview', { text, patientId }),
  audit: () => get<AuditEntry[]>('/api/audit'),
  auditEntry: (id: number) => get<AuditEntry>(`/api/audit/${id}`),

  settings: () => get<Settings>('/api/settings'),
  saveSettings: (s: Partial<Settings> & { apiKey?: string; clearApiKey?: boolean }) => put<Settings>('/api/settings', s),
  testConnection: () => post<{ ok: boolean; provider: string; model: string; reply: string }>('/api/settings/test'),
}

// ---- small shared formatters ----

export const fmtTime = (iso: string) => new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
export const fmtDate = (iso: string) => new Date(iso).toLocaleDateString([], { day: '2-digit', month: 'short', year: 'numeric' })
export function fmtDateTime(iso: string) {
  const d = new Date(iso)
  const today = new Date()
  const sameDay = d.toDateString() === today.toDateString()
  return sameDay ? `Today ${fmtTime(iso)}` : `${d.toLocaleDateString([], { day: '2-digit', month: 'short' })} ${fmtTime(iso)}`
}
/** yyyy-MM-dd for a local date, optionally offset by days. */
export function isoDay(offsetDays = 0) {
  const d = new Date()
  d.setDate(d.getDate() + offsetDays)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}
export const errorText = (e: unknown) => (e instanceof Error ? e.message : String(e))

export const categoryLabels: Record<string, string> = {
  appointment: 'Appointment',
  prescription: 'Prescription',
  test_results: 'Test results',
  sick_note: 'Certificate',
  referral: 'Referral',
  records_admin: 'Records / admin',
  billing: 'Billing',
  complaint: 'Complaint',
  clinical_query: 'Clinical query',
  other: 'Other',
}
export const roleLabels: Record<string, string> = {
  reception: 'Reception',
  admin: 'Admin',
  nurse: 'Nurse',
  gp: 'GP',
  practice_manager: 'Practice manager',
}
export const purposeLabels: Record<string, string> = {
  'inbox-triage': 'Inbox triage',
  'letter-draft': 'Letter draft',
  'assistant-chat': 'Assistant chat',
  'connection-test': 'Connection test',
}
