import { describe, expect, it } from 'vitest'
import type { ClassItem } from '../api'
import { activeCount, applyFilters, emptyFilters, facets, filtersFromParams, filtersToParams, fitsWindow, type ClassFilters } from './classFilters'
import { parseYear, yearLabel } from './years'

let n = 0
const cls = (over: Partial<ClassItem> = {}): ClassItem => ({
  id: `c${++n}`, title: 'Year 6 Maths', subjectId: 'maths', subject: 'Maths', yearLevel: 6, yearLabel: 'Year 6', description: null,
  teacherId: 't1', teacherName: 'Ms Chen', teacherBio: null, capacity: 8, enrolled: 4, seatsLeft: 4, waitlistCount: 0,
  priceCents: 42000, priceNote: 'per term', dayOfWeek: 'Tuesday', startTime: '16:00', durationMinutes: 60,
  startDate: '2027-02-01', endDate: '2027-04-30', room: null, roomId: null, venueName: null, venueAddress: null, mine: [],
  ...over,
})
const f = (over: Partial<ClassFilters>): ClassFilters => ({ ...emptyFilters, ...over })

const maths6 = cls()
const maths8 = cls({ title: 'Year 8 Maths', yearLevel: 8, yearLabel: 'Year 8', dayOfWeek: 'Thursday', startTime: '17:30' })
const english6 = cls({ title: 'Year 6 English', subjectId: 'eng', subject: 'English', teacherId: 't2', teacherName: 'Mr Patel', dayOfWeek: 'Wednesday', startTime: '18:30', seatsLeft: 0, enrolled: 8 })
const sat = cls({ title: 'Year 8 Science', subjectId: 'sci', subject: 'Science', yearLevel: 8, yearLabel: 'Year 8', teacherId: 't2', teacherName: 'Mr Patel', dayOfWeek: 'Saturday', startTime: '09:00' })
const unsetYear = cls({ title: 'Art club', subjectId: 'art', subject: 'Art', yearLevel: null, yearLabel: null, startTime: '19:00' })
const all = [maths6, maths8, english6, sat, unsetYear]
const titles = (list: ClassItem[]) => list.map(c => c.title)

describe('year levels', () => {
  it('reads how families write a year', () => {
    expect(parseYear('Year 5')).toBe(5)
    expect(parseYear('yr 5')).toBe(5)
    expect(parseYear('Year5')).toBe(5)
    expect(parseYear('5')).toBe(5)
    expect(parseYear('Year 12')).toBe(12)
    expect(parseYear('Kindergarten')).toBe(0)
    expect(parseYear('kindy')).toBe(0)
    expect(parseYear('K')).toBe(0)
  })
  it('does not guess at things it cannot read', () => {
    expect(parseYear('')).toBeNull()
    expect(parseYear(null)).toBeNull()
    expect(parseYear('Year 13')).toBeNull()
    expect(parseYear('Years 5-6')).toBeNull()
    expect(parseYear('Stage 3')).toBeNull()
  })
  it('labels the same way the server does', () => {
    expect(yearLabel(0)).toBe('Kindergarten')
    expect(yearLabel(6)).toBe('Year 6')
  })
})

describe('time window', () => {
  it('needs the whole class inside the window', () => {
    const c = { startTime: '17:30', durationMinutes: 60 }          // 5:30 to 6:30 pm
    expect(fitsWindow(c, '18:00', '21:00')).toBe(false)             // starts before 6 pm
    expect(fitsWindow(c, '17:00', '19:00')).toBe(true)
    expect(fitsWindow(c, '', '18:00')).toBe(false)                  // runs past 6 pm
    expect(fitsWindow(c, '17:30', '18:30')).toBe(true)              // touching both ends still fits
  })
  it('takes an open end', () => {
    expect(fitsWindow({ startTime: '20:30', durationMinutes: 60 }, '18:00', '')).toBe(true)
    expect(fitsWindow({ startTime: '09:00', durationMinutes: 60 }, '18:00', '')).toBe(false)
  })
  it('keeps evening classes only', () => {
    expect(titles(applyFilters(all, f({ from: '18:00', to: '21:00' })))).toEqual(['Year 6 English', 'Art club'])
  })
})

describe('filters', () => {
  it('does nothing when empty', () => expect(applyFilters(all, emptyFilters)).toHaveLength(5))
  it('filters by year, but never hides a class whose year is not set', () => {
    expect(titles(applyFilters(all, f({ year: 8 })))).toEqual(['Year 8 Maths', 'Year 8 Science', 'Art club'])
  })
  it('combines year with subject and teacher', () => {
    expect(titles(applyFilters(all, f({ year: 6, subjectId: 'maths' })))).toEqual(['Year 6 Maths'])
    expect(titles(applyFilters(all, f({ teacherId: 't2' })))).toEqual(['Year 6 English', 'Year 8 Science'])
  })
  it('filters by day, seats and words', () => {
    expect(titles(applyFilters(all, f({ days: ['Saturday', 'Sunday'] })))).toEqual(['Year 8 Science'])
    expect(titles(applyFilters(all, f({ hasSeats: true, subjectId: 'eng' })))).toEqual([])
    expect(titles(applyFilters(all, f({ q: 'patel science' })))).toEqual(['Year 8 Science'])
    expect(titles(applyFilters(all, f({ q: 'YEAR 8' })))).toEqual(['Year 8 Maths', 'Year 8 Science'])
  })
  it('counts the filters in use', () => {
    expect(activeCount(emptyFilters)).toBe(0)
    expect(activeCount(f({ year: 0, days: ['Monday'], from: '18:00', hasSeats: true }))).toBe(4)   // Kindergarten (0) counts
  })
})

describe('dropdown options follow the other filters', () => {
  it('offers only the subjects taught in the chosen year, and keeps every year listed', () => {
    const x = facets(all, f({ year: 6 }))
    expect(x.subjects.map(s => s.label)).toEqual(['Art', 'English', 'Maths'])   // Art has no year set, so it is never excluded
    expect(x.years.map(y => y.value)).toEqual([6, 8])                           // Year itself ignores the year choice
  })
  it('offers only the teachers who teach the chosen subject', () => {
    expect(facets(all, f({ subjectId: 'maths' })).teachers.map(t => t.label)).toEqual(['Ms Chen'])
  })
  it('keeps a chosen option visible even when nothing matches, so it can be cleared', () => {
    const x = facets(all, f({ subjectId: 'eng', hasSeats: true }))
    expect(x.subjects.find(s => s.value === 'eng')?.count).toBe(0)
  })
  it('sorts years in order and subjects alphabetically', () => {
    const x = facets(all, emptyFilters)
    expect(x.years.map(y => y.value)).toEqual([6, 8])
    expect(x.subjects.map(s => s.label)).toEqual(['Art', 'English', 'Maths', 'Science'])
  })
})

describe('filters in the page address', () => {
  it('survives a round trip', () => {
    const start = f({ year: 0, subjectId: 's1', teacherId: 't1', days: ['Tuesday', 'Thursday'], from: '18:00', to: '21:00', hasSeats: true, q: 'algebra' })
    expect(filtersFromParams(filtersToParams(start))).toEqual(start)
  })
  it('writes nothing for empty filters', () => expect(filtersToParams(emptyFilters).toString()).toBe(''))
  it('ignores junk in a hand-edited link', () => {
    const p = new URLSearchParams('year=99&days=Funday,Monday&from=25:00&to=18:60&seats=yes')
    expect(filtersFromParams(p)).toEqual(f({ days: ['Monday'] }))
  })
})
