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
export interface Me { id: string; name: string; email: string; tenants: { slug: string; name: string; role: Role }[] }

export interface MyClassStatus {
  studentId: string
  state: 'enrolled' | 'offered' | 'waitlisted' | 'none'
  enrolmentId: string | null
  waitlistId: string | null
  offerExpiresAt: string | null
}
export interface ClassItem {
  id: string; title: string; subject: string; description: string | null
  teacherId: string; teacherName: string; teacherBio: string | null
  capacity: number; enrolled: number; seatsLeft: number; waitlistCount: number
  priceCents: number; priceNote: string
  dayOfWeek: string; startTime: string; durationMinutes: number
  startDate: string; endDate: string; room: string | null
  mine: MyClassStatus[]
}
export interface Student {
  id: string; firstName: string; yearLevel: string | null
  enrolments: { enrolmentId: string; seriesId: string; title: string; dayOfWeek: string; startTime: string; teacherName: string }[]
  waitlist: { waitlistId: string; seriesId: string; title: string; status: 'Waiting' | 'Offered'; position: number | null; offerExpiresAt: string | null }[]
}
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
