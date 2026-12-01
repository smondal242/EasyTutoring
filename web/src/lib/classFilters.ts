import type { ClassItem } from '../api'

/** What a family (or the owner) has narrowed the class list to. Empty means "any". */
export interface ClassFilters {
  year: number | null
  subjectId: string | null
  teacherId: string | null
  /** Day names such as 'Tuesday'; empty means every day. */
  days: string[]
  /** 'HH:mm' bounds of the time window a class must fit inside (starts at or after `from`, ends by `to`); '' means open. */
  from: string
  to: string
  hasSeats: boolean
  q: string
}

export const emptyFilters: ClassFilters = { year: null, subjectId: null, teacherId: null, days: [], from: '', to: '', hasSeats: false, q: '' }

export const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']
export const WEEKDAYS = DAYS.slice(0, 5)
export const WEEKEND = DAYS.slice(5)

/** One-tap time windows. */
export const TIME_PRESETS = [
  { label: 'After school', from: '15:00', to: '18:00' },
  { label: 'Evening', from: '18:00', to: '21:00' },
]

const toMinutes = (hhmm: string) => {
  const [h, m] = hhmm.split(':').map(Number)
  return h * 60 + (m || 0)
}

/** True when the class runs entirely inside the window: a 5:30 to 6:30 pm class is not "between 6 pm and 9 pm". */
export function fitsWindow(c: Pick<ClassItem, 'startTime' | 'durationMinutes'>, from: string, to: string): boolean {
  const start = toMinutes(c.startTime)
  const end = start + c.durationMinutes
  if (from && start < toMinutes(from)) return false
  if (to && end > toMinutes(to)) return false
  return true
}

type Skip = 'year' | 'subject' | 'teacher'

/**
 * Does the class pass the filters? `skip` leaves one dropdown out, which is how each dropdown works out
 * what it can still offer given everything else that is chosen.
 * A class whose year has not been set yet (older classes) is never hidden by the year filter, so no class disappears from view.
 */
export function matches(c: ClassItem, f: ClassFilters, skip?: Skip): boolean {
  if (skip !== 'year' && f.year !== null && c.yearLevel !== null && c.yearLevel !== f.year) return false
  if (skip !== 'subject' && f.subjectId && c.subjectId !== f.subjectId) return false
  if (skip !== 'teacher' && f.teacherId && c.teacherId !== f.teacherId) return false
  if (f.days.length > 0 && !f.days.includes(c.dayOfWeek)) return false
  if ((f.from || f.to) && !fitsWindow(c, f.from, f.to)) return false
  if (f.hasSeats && c.seatsLeft <= 0) return false
  const q = f.q.trim().toLowerCase()
  if (q) {
    const hay = [c.title, c.subject, c.yearLabel ?? '', c.teacherName, c.description ?? ''].join(' ').toLowerCase()
    if (!q.split(/\s+/).every(word => hay.includes(word))) return false
  }
  return true
}

export const applyFilters = (classes: ClassItem[], f: ClassFilters) => classes.filter(c => matches(c, f))

export interface Facet<T> { value: T; label: string; count: number }
export interface Facets { years: Facet<number>[]; subjects: Facet<string>[]; teachers: Facet<string>[] }

/**
 * The options each dropdown offers, with how many classes each would give. Each dropdown counts against the other filters
 * only, so choosing Year 6 narrows the subjects to those taught in Year 6 while Year itself still lists every year.
 * The current choice is always kept in its list, even at zero, so it can be seen and cleared.
 */
export function facets(classes: ClassItem[], f: ClassFilters): Facets {
  const tally = <T,>(skip: Skip, key: (c: ClassItem) => T | null, label: (c: ClassItem) => string): Map<T, Facet<T>> => {
    const out = new Map<T, Facet<T>>()
    for (const c of classes) {
      const k = key(c)
      if (k === null) continue
      const entry = out.get(k) ?? { value: k, label: label(c), count: 0 }
      if (matches(c, f, skip)) entry.count++
      out.set(k, entry)
    }
    return out
  }
  const years = tally('year', c => c.yearLevel, c => c.yearLabel ?? '')
  const subjects = tally('subject', c => c.subjectId, c => c.subject)
  const teachers = tally('teacher', c => c.teacherId, c => c.teacherName)
  const list = <T,>(m: Map<T, Facet<T>>, selected: T | null, sort: (a: Facet<T>, b: Facet<T>) => number) =>
    [...m.values()].filter(x => x.count > 0 || x.value === selected).sort(sort)
  return {
    years: list(years, f.year, (a, b) => (a.value as number) - (b.value as number)),
    subjects: list(subjects, f.subjectId, (a, b) => a.label.localeCompare(b.label)),
    teachers: list(teachers, f.teacherId, (a, b) => a.label.localeCompare(b.label)),
  }
}

/** How many filters are switched on (for the "Filters (3)" button). */
export const activeCount = (f: ClassFilters) =>
  (f.year !== null ? 1 : 0) + (f.subjectId ? 1 : 0) + (f.teacherId ? 1 : 0) + (f.days.length ? 1 : 0)
  + (f.from || f.to ? 1 : 0) + (f.hasSeats ? 1 : 0) + (f.q.trim() ? 1 : 0)

// ---- The filters live in the page URL (?year=6&day=Tuesday...), so a refresh, Back or a shared link keeps the view ----

export function filtersToParams(f: ClassFilters): URLSearchParams {
  const p = new URLSearchParams()
  if (f.year !== null) p.set('year', String(f.year))
  if (f.subjectId) p.set('subject', f.subjectId)
  if (f.teacherId) p.set('teacher', f.teacherId)
  if (f.days.length) p.set('days', f.days.join(','))
  if (f.from) p.set('from', f.from)
  if (f.to) p.set('to', f.to)
  if (f.hasSeats) p.set('seats', '1')
  if (f.q.trim()) p.set('q', f.q)   // untrimmed, so a space typed between two words is not swallowed mid-typing
  return p
}

const TIME = /^([01]\d|2[0-3]):[0-5]\d$/

export function filtersFromParams(p: URLSearchParams): ClassFilters {
  const year = p.get('year')
  const n = year !== null && /^\d{1,2}$/.test(year) ? Number(year) : null
  const days = (p.get('days') ?? '').split(',').filter(d => DAYS.includes(d))
  const from = p.get('from') ?? ''
  const to = p.get('to') ?? ''
  return {
    year: n !== null && n >= 0 && n <= 12 ? n : null,
    subjectId: p.get('subject') || null,
    teacherId: p.get('teacher') || null,
    days: DAYS.filter(d => days.includes(d)),
    from: TIME.test(from) ? from : '',
    to: TIME.test(to) ? to : '',
    hasSeats: p.get('seats') === '1',
    q: p.get('q') ?? '',
  }
}
