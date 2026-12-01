import { useState } from 'react'
import { ChevronDown, Search, SlidersHorizontal, X } from 'lucide-react'
import { to12h, type ClassItem } from '../api'
import { Button, Card, inputCls } from '../ui'
import { cn } from '../lib/utils'
import {
  activeCount, DAYS, emptyFilters, facets, TIME_PRESETS, WEEKDAYS, WEEKEND, type ClassFilters,
} from '../lib/classFilters'
import { yearLabel } from '../lib/years'

/** Times offered in the window pickers: every half hour from 6 am to 10 pm. */
const TIMES = Array.from({ length: 33 }, (_, i) => {
  const mins = 6 * 60 + i * 30
  return `${String(Math.floor(mins / 60)).padStart(2, '0')}:${String(mins % 60).padStart(2, '0')}`
})

export interface Kid { id: string; name: string; year: number }

const chip = (on: boolean) => cn(
  'inline-flex h-9 items-center rounded-full border px-3.5 text-sm font-medium transition focus-visible:outline-none focus-visible:ring-4 focus-visible:ring-ring/15',
  on ? 'border-primary bg-primary text-primary-foreground' : 'bg-card text-foreground hover:bg-muted',
)

const sameDays = (a: string[], b: string[]) => a.length === b.length && b.every(d => a.includes(d))

/**
 * Narrow a long class list: year, subject, teacher, and (under "More") days, a time window and open seats.
 * Each dropdown only lists what the other filters leave, with a count, so a parent cannot pick a dead end.
 */
export default function ClassFilterBar({ classes, filters, onChange, shown, kids }: {
  classes: ClassItem[]; filters: ClassFilters; onChange: (f: ClassFilters) => void; shown: number; kids: Kid[]
}) {
  const f = filters
  const set = (patch: Partial<ClassFilters>) => onChange({ ...f, ...patch })
  const x = facets(classes, f)
  const n = activeCount(f)
  const moreActive = f.days.length > 0 || !!f.from || !!f.to || f.hasSeats
  const [more, setMore] = useState(moreActive)
  const [q, setQ] = useState(f.q)

  const toggleDay = (d: string) => set({ days: DAYS.filter(x => (x === d ? !f.days.includes(d) : f.days.includes(x))) })

  return (
    <Card className="animate-rise space-y-4 p-4 sm:p-5" aria-label="Filter classes">
      {kids.length > 0 && (
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-sm font-medium text-muted-foreground">Classes for</span>
          {kids.map(k => (
            <button key={k.id} type="button" className={chip(f.year === k.year)} aria-pressed={f.year === k.year}
              onClick={() => set({ year: f.year === k.year ? null : k.year })}>
              {k.name} · {yearLabel(k.year)}
            </button>
          ))}
        </div>
      )}

      <label className="relative block">
        <span className="sr-only">Search classes</span>
        <Search className="pointer-events-none absolute left-3.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
        <input className={cn(inputCls, 'pl-10')} type="search" placeholder="Search classes" value={q}
          onChange={e => { setQ(e.target.value); set({ q: e.target.value }) }} />
      </label>

      <div className="grid gap-3 sm:grid-cols-3">
        <label className="block">
          <span className="sr-only">Year level</span>
          <select className={inputCls} value={f.year ?? ''} onChange={e => set({ year: e.target.value === '' ? null : Number(e.target.value) })}>
            <option value="">All years</option>
            {x.years.map(o => <option key={o.value} value={o.value}>{yearLabel(o.value)} ({o.count})</option>)}
          </select>
        </label>
        <label className="block">
          <span className="sr-only">Subject</span>
          <select className={inputCls} value={f.subjectId ?? ''} onChange={e => set({ subjectId: e.target.value || null })}>
            <option value="">All subjects</option>
            {x.subjects.map(o => <option key={o.value} value={o.value}>{o.label} ({o.count})</option>)}
          </select>
        </label>
        <label className="block">
          <span className="sr-only">Teacher</span>
          <select className={inputCls} value={f.teacherId ?? ''} onChange={e => set({ teacherId: e.target.value || null })}>
            <option value="">All teachers</option>
            {x.teachers.map(o => <option key={o.value} value={o.value}>{o.label} ({o.count})</option>)}
          </select>
        </label>
      </div>

      <div>
        <button type="button" className="inline-flex items-center gap-1.5 text-sm font-medium text-primary hover:underline"
          aria-expanded={more} onClick={() => setMore(m => !m)}>
          <SlidersHorizontal className="size-4" />Days, time and seats{moreActive && ' (on)'}
          <ChevronDown className={cn('size-4 transition', more && 'rotate-180')} />
        </button>

        {more && (
          <div className="mt-3 space-y-4 border-t pt-4">
            <div>
              <p className="mb-2 text-sm font-medium">Days</p>
              <div className="flex flex-wrap gap-2">
                {DAYS.map(d => <button key={d} type="button" className={chip(f.days.includes(d))} aria-pressed={f.days.includes(d)} onClick={() => toggleDay(d)}>{d.slice(0, 3)}</button>)}
                <button type="button" className={chip(sameDays(f.days, WEEKDAYS))} aria-pressed={sameDays(f.days, WEEKDAYS)}
                  onClick={() => set({ days: sameDays(f.days, WEEKDAYS) ? [] : WEEKDAYS })}>Weekdays</button>
                <button type="button" className={chip(sameDays(f.days, WEEKEND))} aria-pressed={sameDays(f.days, WEEKEND)}
                  onClick={() => set({ days: sameDays(f.days, WEEKEND) ? [] : WEEKEND })}>Weekends</button>
              </div>
            </div>

            <div>
              <p className="mb-2 text-sm font-medium">Time of day <span className="font-normal text-muted-foreground">(the whole class must fit inside)</span></p>
              <div className="flex flex-wrap items-center gap-2">
                {TIME_PRESETS.map(p => {
                  const on = f.from === p.from && f.to === p.to
                  return <button key={p.label} type="button" className={chip(on)} aria-pressed={on} onClick={() => set(on ? { from: '', to: '' } : { from: p.from, to: p.to })}>{p.label}</button>
                })}
                <label className="flex items-center gap-2 text-sm">
                  <span className="text-muted-foreground">From</span>
                  <select className={cn(inputCls, 'h-9 w-auto')} value={f.from} onChange={e => set({ from: e.target.value })} aria-label="From time">
                    <option value="">Any time</option>
                    {TIMES.map(t => <option key={t} value={t}>{to12h(t)}</option>)}
                  </select>
                </label>
                <label className="flex items-center gap-2 text-sm">
                  <span className="text-muted-foreground">to</span>
                  <select className={cn(inputCls, 'h-9 w-auto')} value={f.to} onChange={e => set({ to: e.target.value })} aria-label="To time">
                    <option value="">Any time</option>
                    {TIMES.map(t => <option key={t} value={t}>{to12h(t)}</option>)}
                  </select>
                </label>
              </div>
            </div>

            <label className="flex w-fit cursor-pointer items-center gap-2 text-sm font-medium">
              <input type="checkbox" className="size-4 accent-primary" checked={f.hasSeats} onChange={e => set({ hasSeats: e.target.checked })} />
              Only classes with seats left
            </label>
          </div>
        )}
      </div>

      <div className="flex flex-wrap items-center justify-between gap-2 border-t pt-3 text-sm">
        <p className="text-muted-foreground" role="status">
          {n === 0 ? `${classes.length} classes` : `Showing ${shown} of ${classes.length} classes`}
        </p>
        {n > 0 && <Button size="sm" variant="ghost" onClick={() => { setQ(''); onChange(emptyFilters) }}><X />Clear filters ({n})</Button>}
      </div>
    </Card>
  )
}
