// Small typed fetch client. Same-origin (/api) in dev via the Vite proxy and in prod via the API host.
// TODO: replace the hand-written types with a client generated from /openapi/v1.json (openapi-typescript or Orval).

export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string) {
    super(message)
  }
}

export async function api<T = unknown>(path: string, init: { method?: string; body?: unknown } = {}): Promise<T> {
  const res = await fetch(`/api${path}`, {
    method: init.method ?? 'GET',
    credentials: 'same-origin',
    headers: {
      'Content-Type': 'application/json',
      'X-Requested-With': 'easytutoring-web', // required by the API for non-GET calls (CSRF defence)
    },
    body: init.body === undefined ? undefined : JSON.stringify(init.body),
  })
  if (!res.ok) {
    let code = 'error'
    let message = 'Something went wrong. Please try again.'
    try {
      const data = await res.json()
      code = data.code ?? code
      message = data.message ?? message
    } catch { /* non-JSON error */ }
    throw new ApiError(res.status, code, res.status === 429 ? 'Too many attempts. Please wait a minute.' : message)
  }
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export type Role = 'Owner' | 'Teacher' | 'Parent'
export interface Me { id: string; name: string; email: string; tenants: { slug: string; name: string; role: Role }[]; isPlatformAdmin: boolean }

// ---------- Platform (the people who run EasyTutoring; counts only, never student/teacher details) ----------
export interface PlatformCentre {
  id: string; name: string; slug: string; createdAt: string
  owners: { userId: string; name: string; email: string }[]
  teachers: number; students: number; families: number; activeClasses: number; lastActivity: string | null
}
export interface PlatformAuditItem { id: string; at: string; actor: string; action: string; centreName: string | null; centreSlug: string | null; detail: string | null }
export interface PlatformResult { id: string | null; message: string; devLink?: string | null }

export interface MyClassStatus {
  studentId: string
  state: 'enrolled' | 'offered' | 'waitlisted' | 'none'
  enrolmentId: string | null
  waitlistId: string | null
  offerExpiresAt: string | null
}
export interface ClassItem {
  id: string; title: string; subjectId: string; subject: string; yearLevel: number | null; yearLabel: string | null; description: string | null
  teacherId: string; teacherName: string; teacherBio: string | null
  capacity: number; enrolled: number; seatsLeft: number; waitlistCount: number
  priceCents: number; priceNote: string
  dayOfWeek: string; startTime: string; durationMinutes: number
  startDate: string; endDate: string; room: string | null; roomId: string | null; venueName: string | null; venueAddress: string | null
  mine: MyClassStatus[]
}
export interface Student {
  id: string; firstName: string; yearLevel: string | null
  enrolments: { enrolmentId: string; seriesId: string; title: string; dayOfWeek: string; startTime: string; teacherName: string }[]
  waitlist: { waitlistId: string; seriesId: string; title: string; status: 'Waiting' | 'Offered'; position: number | null; offerExpiresAt: string | null }[]
}
/** A subject in the centre's list (owner only). `usedBy` are the active classes that teach it. */
export interface Subject { id: string; name: string; archived: boolean; usedBy: string[] }
export interface Teacher { id: string; name: string; bio: string | null; photoUrl: string | null }
export interface CalendarItem {
  sessionId: string; seriesId: string; title: string; subject: string; teacherName: string
  startsAt: string; endsAt: string; room: string | null; status: string
}
export interface NotificationItem { id: string; type: string; title: string; body: string; createdAt: string; read: boolean }
export interface Analytics {
  activeClasses: number; totalSeats: number; filledSeats: number; fillRate: number
  waitingFamilies: number; outstandingOffers: number; emptySeatValueCents: number
  classes: { classId: string; title: string; capacity: number; enrolled: number; waitlistCount: number; fillRate: number }[]
}

/** "Priya" from "Priya Parent", but "Ms Chen" stays whole (a title on its own is not a name). */
export const firstName = (name: string) => {
  const parts = name.trim().split(/\s+/)
  return /^(mr|mrs|ms|miss|mx|dr|prof)\.?$/i.test(parts[0] ?? '') ? name.trim() : (parts[0] || name)
}

/** Multipart upload (one file under the field name "file"); the browser sets the multipart Content-Type. */
export async function upload<T = unknown>(path: string, file: File): Promise<T> {
  const body = new FormData()
  body.append('file', file)
  const res = await fetch(`/api${path}`, {
    method: 'POST', credentials: 'same-origin', body,
    headers: { 'X-Requested-With': 'easytutoring-web' },
  })
  if (!res.ok) {
    let message = res.status === 413 ? 'That file is too large.' : 'Upload failed. Please try again.'
    try { message = (await res.json()).message ?? message } catch { /* non-JSON */ }
    throw new ApiError(res.status, 'upload_failed', message)
  }
  return res.json() as Promise<T>
}
export const fileUrl = (slug: string, id: string, download = false) => `/api/centre/${slug}/attachments/${id}${download ? '?download=true' : ''}`
export const fileSize = (bytes: number) => bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`
/** "Mon 3 Mar" for a yyyy-mm-dd calendar date. */
export const fmtDate = (d: string) =>
  new Intl.DateTimeFormat('en-AU', { timeZone: 'UTC', weekday: 'short', day: 'numeric', month: 'short' }).format(new Date(`${d}T00:00:00Z`))

// ---------- Teaching ----------
export interface TeacherInfo { id: string; name: string; bio: string | null; photoUrl: string | null; hasLogin: boolean; email: string | null }
export interface TeachClass {
  id: string; title: string; subject: string; dayOfWeek: string; startTime: string; durationMinutes: number; room: string | null
  teacherName: string; enrolled: number; curriculumId: string | null; curriculumTitle: string | null
  topicsCovered: number; topicsTotal: number; currentWeek: number; totalWeeks: number; pendingWrapUps: number; nextSessionAt: string | null
}
export interface TeachSession { sessionId: string; seriesId: string; classTitle: string; startsAt: string; endsAt: string; room: string | null; wrappedUp: boolean }
export interface TeachOverview { classes: TeachClass[]; upcoming: TeachSession[]; needsWrapUp: TeachSession[] }
export interface RosterStudent {
  studentId: string; firstName: string; yearLevel: string | null; notes: string | null; parentFirstNames: string; present: number; late: number; absent: number
  progress: Progress | null; homeworkDone: number; homeworkLate: number; homeworkMissing: number
}
export type ProgressFlag = 'OnTrack' | 'NeedsAttention' | 'Excelling'
export interface Progress { id: string; flag: ProgressFlag; comment: string | null; shared: boolean; createdAt: string; authorName: string | null }
export interface Announcement { id: string; body: string; createdAt: string; authorName: string }
export type HomeworkStatus = 'Done' | 'Late' | 'Missing'
export interface SessionRow { sessionId: string; startsAt: string; endsAt: string; status: string; isPast: boolean; wrappedUp: boolean }
export type TopicStatus = 'Covered' | 'Partial' | null
export interface TopicRow { id: string; position: number; title: string; details: string | null; plannedWeek: number | null; status: TopicStatus; updatedAt: string | null; resources?: AttachmentInfo[] | null }
export interface ClassCurriculum { id: string; title: string; canEdit: boolean; covered: number; partial: number; total: number; behind: number; topics: TopicRow[] }
export interface AttachmentInfo { id: string; fileName: string; sizeBytes: number }
export interface HomeworkItem { id: string; seriesId: string; sessionId: string | null; title: string; instructions: string | null; dueDate: string | null; createdAt: string; attachments: AttachmentInfo[]; completion?: { studentId: string; status: HomeworkStatus }[] | null }
export interface CurriculumOption { id: string; title: string; subject: string; teacherName: string }
export interface TeachClassDetail {
  class: TeachClass; roster: RosterStudent[]; sessions: SessionRow[]; curriculum: ClassCurriculum | null
  homework: HomeworkItem[]; assignableCurricula: CurriculumOption[]; announcements: Announcement[] | null
}
export type AttendanceStatus = 'Present' | 'Late' | 'Absent'
export interface WrapUp {
  sessionId: string; seriesId: string; classTitle: string; startsAt: string; wrappedUp: boolean
  students: { studentId: string; firstName: string; notes: string | null; status: AttendanceStatus | null }[]
  topics: TopicRow[]; note: string | null; shareNoteWithParents: boolean
  coveredTopicIds: string[]; partialTopicIds: string[]; homework: HomeworkItem[]
}
export interface CurriculumSummary { id: string; title: string; subject: string; description: string | null; teacherId: string; teacherName: string; canEdit: boolean; topicCount: number; usedBy: string[] }
export interface CurriculumDetail { id: string; title: string; subject: string; description: string | null; teacherId: string; teacherName: string; canEdit: boolean; topics: TopicRow[]; usedBy: string[] }
export interface Learning {
  studentId: string; studentName: string; seriesId: string; classTitle: string; teacherName: string
  homework: HomeworkItem[]
  curriculum: { title: string; covered: number; total: number; currentWeek: number; totalWeeks: number; topics: TopicRow[] } | null
  notes: { sessionStartsAt: string; note: string }[]
  present: number; late: number; absent: number
  progress: Progress | null; announcements: Announcement[] | null
}

// ---------- Venues and rooms (owner only) ----------
export interface Room { id: string; name: string; capacity: number | null; archived: boolean; usedBy: string[] }
export interface Venue { id: string; name: string; address: string | null; archived: boolean; rooms: Room[] }

// ---------- Scores and term report ----------
export interface Assessment {
  id: string; title: string; date: string; maxScore: number; shared: boolean
  scores: { studentId: string; score: number }[]; averagePercent: number | null
}
export interface TermReport {
  centreName: string; studentName: string; yearLevel: string | null; classTitle: string; subject: string; teacherName: string
  startDate: string; endDate: string; sessionsHeld: number; sessionsTotal: number; generatedAt: string
  attendance: { present: number; late: number; absent: number; ratePercent: number | null }
  homework: { done: number; late: number; missing: number; ratePercent: number | null }
  curriculum: { title: string; covered: number; partial: number; total: number; topics: { title: string; status: TopicStatus }[] } | null
  results: { title: string; date: string; score: number; maxScore: number; percent: number | null }[]
  checkIns: Progress[]
}
/** 18 -> "18", 17.5 -> "17.5" */
export const num = (n: number) => String(Math.round(n * 100) / 100)

export interface FeeLine {
  enrolmentId: string; studentId: string; studentName: string; classId: string; classTitle: string; priceNote: string
  feeCents: number; paidCents: number; outstandingCents: number; lastPaymentId: string | null
}
export interface FamilyFees {
  userId: string; name: string; email: string; status: 'paid' | 'owing' | 'none'
  feeCents: number; paidCents: number; outstandingCents: number; lastRemindedAt: string | null; lines: FeeLine[]
}
export interface FeesSummary {
  totalFeeCents: number; totalPaidCents: number; totalOutstandingCents: number
  familiesPaid: number; familiesOwing: number; families: FamilyFees[]
}

/** "3 hours ago", "2 days ago" */
export const ago = (iso: string) => {
  const mins = Math.max(0, Math.round((Date.now() - new Date(iso).getTime()) / 60000))
  if (mins < 1) return 'just now'
  if (mins < 60) return `${mins} min ago`
  const h = Math.round(mins / 60)
  if (h < 24) return `${h} hour${h === 1 ? '' : 's'} ago`
  const d = Math.round(h / 24)
  return `${d} day${d === 1 ? '' : 's'} ago`
}

/** "$480" for whole dollars, "$480.50" otherwise. */
export const money = (cents: number) =>
  new Intl.NumberFormat('en-AU', { style: 'currency', currency: 'AUD', minimumFractionDigits: cents % 100 === 0 ? 0 : 2 }).format(cents / 100)

const TZ = 'Australia/Sydney'
export const fmtDateTime = (iso: string) =>
  new Intl.DateTimeFormat('en-AU', { timeZone: TZ, weekday: 'short', day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' }).format(new Date(iso))
export const fmtTime = (iso: string) =>
  new Intl.DateTimeFormat('en-AU', { timeZone: TZ, hour: 'numeric', minute: '2-digit' }).format(new Date(iso))
export const fmtDay = (iso: string) =>
  new Intl.DateTimeFormat('en-AU', { timeZone: TZ, weekday: 'long', day: 'numeric', month: 'long' }).format(new Date(iso))
export const dayKey = (iso: string) =>
  new Intl.DateTimeFormat('en-CA', { timeZone: TZ }).format(new Date(iso)) // yyyy-mm-dd in Sydney
/** "7 Dec - 14 Feb 2027" from two yyyy-mm-dd dates (calendar dates, no time zone shifting). */
export const fmtRange = (start: string, end: string) => {
  const f = (d: string, withYear: boolean) =>
    new Intl.DateTimeFormat('en-AU', { timeZone: 'UTC', day: 'numeric', month: 'short', ...(withYear ? { year: 'numeric' } : {}) }).format(new Date(`${d}T00:00:00Z`))
  return `${f(start, start.slice(0, 4) !== end.slice(0, 4))} – ${f(end, true)}`
}
export const dayParts = (iso: string) => {
  const f = (o: Intl.DateTimeFormatOptions) => new Intl.DateTimeFormat('en-AU', { timeZone: TZ, ...o }).format(new Date(iso))
  return { dow: f({ weekday: 'short' }), day: f({ day: 'numeric' }), mon: f({ month: 'short' }) }
}
export const greeting = () => {
  const h = Number(new Intl.DateTimeFormat('en-AU', { timeZone: TZ, hour: 'numeric', hour12: false }).format(new Date()))
  return h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening'
}
export const to12h = (hhmm: string) => {
  const [h, m] = hhmm.split(':').map(Number)
  return `${((h + 11) % 12) + 1}:${String(m).padStart(2, '0')} ${h < 12 ? 'am' : 'pm'}`
}
