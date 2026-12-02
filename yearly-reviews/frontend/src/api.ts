// Typed client for the .NET API. Same origin in production, Vite proxy in development.

export type FormStatus = 'NotStarted' | 'Draft' | 'Submitted'
export type MeetingStatus = 'NotStarted' | 'InProgress' | 'Completed'
export type CampaignStatus = 'Draft' | 'Open' | 'Closed'
export type Alignment = 'NotApplicable' | 'Missing' | 'Aligned' | 'Slight' | 'Major'
export type ItemKind = 'Rating' | 'Text'
export type Side = 'self' | 'manager'

export interface Me {
  id: number
  login: string
  displayName: string
  title: string
  department: string
  email: string
  isHr: boolean
  isManager: boolean
  reports: number
}

export interface Person { id: number; displayName: string; title: string; department: string }

export interface Permissions {
  role: 'None' | 'Employee' | 'Manager' | 'Hr'
  canEditSelf: boolean
  canEditManager: boolean
  canSeeSelf: boolean
  canSeeManager: boolean
  canStartMeeting: boolean
  canViewMeeting: boolean
  canEditMeeting: boolean
  canReopenMeeting: boolean
  canSign: boolean
  canReopenAsHr: boolean
}

export interface ReviewHeader {
  id: number
  year: number
  campaignTitle: string
  campaignStatus: CampaignStatus
  selfDeadline: string
  managerDeadline: string
  meetingDeadline: string
  employee: Person
  manager: Person
  selfStatus: FormStatus
  selfSubmittedAt: string | null
  managerStatus: FormStatus
  managerSubmittedAt: string | null
  meetingStatus: MeetingStatus
  meetingStartedAt: string | null
  meetingCompletedAt: string | null
  employeeSignedAt: string | null
  managerSignedAt: string | null
  permissions: Permissions
}

export interface FormItem {
  key: string
  kind: ItemKind
  label: string
  question: string
  help: string
  scale: string | null
  required: boolean
  rating: number | null
  text: string
}
export interface FormSection { key: string; title: string; intro: string; items: FormItem[] }
export interface Form { review: ReviewHeader; side: 'Self' | 'Manager'; editable: boolean; sections: FormSection[]; answered: number; requiredCount: number }

export interface SideAnswer { rating: number | null; text: string }
export interface MeetingAnswer { rating: number | null; text: string; discussed: boolean; checkedPrompts: number[] }

export interface MeetingItem {
  key: string
  kind: ItemKind
  label: string
  selfQuestion: string
  managerQuestion: string
  help: string
  scale: string | null
  self: SideAnswer | null
  manager: SideAnswer | null
  gap: number | null
  alignment: Alignment
  attention: boolean
  headline: string
  prompts: string[]
  meeting: MeetingAnswer
}

export interface MeetingStep {
  key: string
  title: string
  intro: string
  prompts: string[]
  noteKey: string | null
  note: MeetingAnswer | null
  items: MeetingItem[]
}

export interface Objective { id: number; title: string; successMeasure: string; position: number }

export interface Meeting {
  review: ReviewHeader
  steps: MeetingStep[]
  nextYear: number
  nextObjectives: Objective[]
  summary: string
  employeeFinalComment: string
  stats: { total: number; discussed: number; major: number; slight: number; aligned: number; attention: number; averageSelf: number | null; averageManager: number | null }
}

export interface CampaignRef {
  id: number
  year: number
  title: string
  status: CampaignStatus
  selfDeadline: string
  managerDeadline: string
  meetingDeadline: string
}

export interface Home {
  campaign: CampaignRef | null
  myReview: ReviewHeader | null
  team: { total: number; selfSubmitted: number; managerSubmitted: number; meetingsDone: number; signed: number } | null
}

export interface HrCampaign extends CampaignRef {
  progress: { total: number; selfSubmitted: number; managerSubmitted: number; meetingsDone: number; signed: number } | null
}

export interface DirectoryPerson {
  id: number
  login: string
  displayName: string
  email: string
  title: string
  department: string
  isActive: boolean
  isHr: boolean
  manager: string | null
}

export interface DevUser { login: string; displayName: string; title: string; department: string; isManager: boolean; isHr: boolean; manager: string | null }

export class ApiError extends Error {
  constructor(public status: number, message: string, public details: { missing?: string[] } | null = null) {
    super(message)
  }
}

/** Called on 401 so the app can send the user to the right login (dev picker or Entra ID). */
let onUnauthorized: () => void = () => {}
export function setUnauthorizedHandler(handler: () => void) {
  onUnauthorized = handler
}

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const res = await fetch(url, {
    method,
    credentials: 'same-origin',
    headers: {
      // Required by the server's CSRF guard on every non-GET call.
      'X-Requested-With': 'fetch',
      ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  })
  if (res.status === 401) {
    onUnauthorized()
    throw new ApiError(401, 'Session expirée, veuillez vous reconnecter.')
  }
  if (!res.ok) {
    let message = `Erreur ${res.status}`
    let details = null
    try {
      const data = await res.json()
      message = data.error ?? message
      details = data.details ?? null
    } catch {
      /* not JSON */
    }
    throw new ApiError(res.status, message, details)
  }
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}

const get = <T>(url: string) => request<T>('GET', url)
const post = <T = void>(url: string, body: unknown = {}) => request<T>('POST', url, body)
const put = <T = void>(url: string, body: unknown) => request<T>('PUT', url, body)
const del = (url: string) => request<void>('DELETE', url)

export const api = {
  authConfig: () => get<{ mode: 'Dev' | 'Windows' | 'Oidc' }>('/api/auth/config'),
  devUsers: () => get<DevUser[]>('/api/auth/dev-users'),
  devLogin: (login: string) => post('/api/auth/dev-login', { login }),
  logout: () => post('/api/auth/logout'),
  me: () => get<Me>('/api/me'),
  meta: () => get<{ scales: { key: string; labels: string[] }[] }>('/api/meta'),

  home: () => get<Home>('/api/home'),
  team: () => get<{ campaign: CampaignRef | null; reviews: ReviewHeader[] }>('/api/team'),
  review: (id: number) => get<ReviewHeader>(`/api/reviews/${id}`),

  form: (id: number, side: Side) => get<Form>(`/api/reviews/${id}/form/${side}`),
  saveAnswers: (id: number, side: Side, answers: { key: string; rating: number | null; text: string }[]) =>
    put(`/api/reviews/${id}/form/${side}/answers`, answers),
  submit: (id: number, side: Side) => post(`/api/reviews/${id}/form/${side}/submit`),

  startMeeting: (id: number) => post(`/api/reviews/${id}/meeting/start`),
  meeting: (id: number) => get<Meeting>(`/api/reviews/${id}/meeting`),
  /** Always send the full state of the item: missing values are cleared. */
  saveMeetingItem: (id: number, key: string, a: MeetingAnswer) => put(`/api/reviews/${id}/meeting/items`, { key, ...a }),
  saveSummary: (id: number, text: string) => put(`/api/reviews/${id}/meeting/summary`, { text }),
  addObjective: (id: number, o: { title: string; successMeasure: string }) => post<Objective>(`/api/reviews/${id}/meeting/objectives`, o),
  updateObjective: (id: number, objectiveId: number, o: { title: string; successMeasure: string }) =>
    put(`/api/reviews/${id}/meeting/objectives/${objectiveId}`, o),
  deleteObjective: (id: number, objectiveId: number) => del(`/api/reviews/${id}/meeting/objectives/${objectiveId}`),
  completeMeeting: (id: number) => post(`/api/reviews/${id}/meeting/complete`),
  reopenMeeting: (id: number) => post(`/api/reviews/${id}/meeting/reopen`),
  sign: (id: number, text: string) => post(`/api/reviews/${id}/sign`, { text }),
  reopenAsHr: (id: number, target: 'self' | 'manager' | 'meeting') => post(`/api/reviews/${id}/reopen`, { target }),

  hrCampaigns: () => get<HrCampaign[]>('/api/hr/campaigns'),
  createCampaign: (c: { year: number; title: string; selfDeadline: string; managerDeadline: string; meetingDeadline: string }) =>
    post<{ id: number; reviews: number }>('/api/hr/campaigns', c),
  setCampaignStatus: (id: number, status: CampaignStatus) => post(`/api/hr/campaigns/${id}/status`, { status }),
  addMissingReviews: (id: number) => post<{ added: number }>(`/api/hr/campaigns/${id}/add-missing`),
  campaignReviews: (id: number) => get<ReviewHeader[]>(`/api/hr/campaigns/${id}/reviews`),
  directory: () => get<{ source: string; lastSync: string | null; people: DirectoryPerson[] }>('/api/hr/directory'),
  syncDirectory: () => post<{ source: string; added: number; updated: number; deactivated: number; withoutManager: number }>('/api/hr/directory/sync'),
}

// ---- formatters & labels ----

export const fmtDate = (iso: string | null) =>
  iso ? new Date(iso.length === 10 ? iso + 'T00:00:00' : iso).toLocaleDateString('fr-CH', { day: 'numeric', month: 'long', year: 'numeric' }) : '—'
export const fmtShort = (iso: string | null) =>
  iso ? new Date(iso.length === 10 ? iso + 'T00:00:00' : iso).toLocaleDateString('fr-CH', { day: 'numeric', month: 'short' }) : '—'
export const errorText = (e: unknown) => (e instanceof Error ? e.message : String(e))

export const formStatusLabel: Record<FormStatus, string> = {
  NotStarted: 'Pas commencée',
  Draft: 'En cours',
  Submitted: 'Soumise',
}
export const meetingStatusLabel: Record<MeetingStatus, string> = {
  NotStarted: 'À planifier',
  InProgress: 'En cours',
  Completed: 'Terminé',
}
export const campaignStatusLabel: Record<CampaignStatus, string> = {
  Draft: 'Brouillon',
  Open: 'Ouverte',
  Closed: 'Clôturée',
}

/** One short sentence: what should happen next on this review, and who does it. */
export function nextStep(r: ReviewHeader): { text: string; tone: 'todo' | 'wait' | 'done' } {
  if (r.meetingStatus === 'Completed') {
    if (r.employeeSignedAt && r.managerSignedAt) return { text: 'Entretien terminé et signé', tone: 'done' }
    if (!r.employeeSignedAt && !r.managerSignedAt) return { text: 'Signatures en attente', tone: 'todo' }
    return { text: r.employeeSignedAt ? 'Signature du manager en attente' : 'Signature du collaborateur en attente', tone: 'todo' }
  }
  if (r.meetingStatus === 'InProgress') return { text: 'Entretien en cours', tone: 'todo' }
  if (r.selfStatus === 'Submitted' && r.managerStatus === 'Submitted') return { text: "Prêt pour l'entretien", tone: 'todo' }
  if (r.selfStatus !== 'Submitted' && r.managerStatus !== 'Submitted') return { text: 'Évaluations en cours', tone: 'wait' }
  return { text: r.selfStatus === 'Submitted' ? "En attente de l'évaluation du manager" : "En attente de l'autoévaluation", tone: 'wait' }
}
