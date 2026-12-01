import { useMemo } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { BookOpen, CalendarDays, Check, Clock, MapPin, NotebookPen, Pencil, Plus, SearchX, Sparkles, Users } from 'lucide-react'
import { api, fmtDateTime, fmtRange, money, to12h, type ClassItem, type Student } from '../api'
import { useAction } from '../actions'
import { base, tq, useMe, useSlug } from '../hooks'
import { Avatar, Badge, Button, CapacityBar, Card, Empty, ErrorBox, Loading, PageTitle, useConfirm } from '../ui'
import { hueOf } from '../lib/utils'
import { applyFilters, emptyFilters, filtersFromParams, filtersToParams } from '../lib/classFilters'
import { parseYear } from '../lib/years'
import ClassFilterBar from './ClassFilterBar'

/** Below this many classes a filter bar is clutter, so it only appears once the list is long enough (or a filter is already on). */
const MIN_CLASSES_FOR_FILTERS = 6

export default function ClassesPage() {
  const slug = useSlug()
  const me = useMe()
  const isOwner = me.data?.tenants.find(t => t.slug === slug)?.role === 'Owner'
  const classes = useQuery({ queryKey: tq(slug, 'classes'), queryFn: () => api<ClassItem[]>(`/centre/${slug}/classes`) })
  const students = useQuery({
    queryKey: tq(slug, 'students'), enabled: !isOwner,
    queryFn: () => api<Student[]>(`/centre/${slug}/students`),
  })

  const [params, setParams] = useSearchParams()
  const filters = useMemo(() => filtersFromParams(params), [params])
  const setFilters = (f: typeof emptyFilters) => setParams(filtersToParams(f), { replace: true })
  const shown = useMemo(() => applyFilters(classes.data ?? [], filters), [classes.data, filters])

  if (classes.isLoading) return <Loading />
  if (classes.error) return <ErrorBox error={classes.error} />
  const names = new Map((students.data ?? []).map(s => [s.id, s.firstName]))
  const all = classes.data ?? []
  const filtering = filtersToParams(filters).size > 0
  // A parent can jump to the year of each child whose year we can read from how the centre registered them.
  const kids = (students.data ?? []).flatMap(s => { const year = parseYear(s.yearLevel); return year === null ? [] : [{ id: s.id, name: s.firstName, year }] })

  return (
    <div className="space-y-5">
      <PageTitle sub={isOwner ? 'Your timetable, capacity and fees.' : 'Book a class, join a waitlist, or change a booking.'}
        action={isOwner ? (
          <div className="hidden gap-2 sm:flex">
            <Button asChild variant="outline"><Link to={`${base(slug)}/subjects`}><BookOpen />Subjects</Link></Button>
            <Button asChild><Link to={`${base(slug)}/classes/new`}><Plus />Add class</Link></Button>
          </div>
        ) : undefined}>
        Classes
      </PageTitle>
      {isOwner && (
        <div className="grid grid-cols-[1fr_auto] gap-2 sm:hidden">
          <Button asChild size="lg"><Link to={`${base(slug)}/classes/new`}><Plus />Add a class</Link></Button>
          <Button asChild size="lg" variant="outline"><Link to={`${base(slug)}/subjects`}><BookOpen />Subjects</Link></Button>
        </div>
      )}
      {(all.length >= MIN_CLASSES_FOR_FILTERS || filtering) && all.length > 0 && (
        <ClassFilterBar classes={all} filters={filters} onChange={setFilters} shown={shown.length} kids={isOwner ? [] : kids} />
      )}
      {classes.data?.length === 0 && <Empty title="No classes yet" icon={CalendarDays} hint={isOwner ? 'Add your first class to get started.' : 'Your centre has not published classes yet.'} />}
      {all.length > 0 && shown.length === 0 && (
        <Empty title="No classes match" icon={SearchX} hint="Try a different year, subject, teacher or time, or clear the filters."
          action={<Button variant="soft" onClick={() => setFilters(emptyFilters)}>Clear filters</Button>} />
      )}
      <div className="grid gap-5 md:grid-cols-2">
        {shown.map(c => <ClassCard key={c.id} c={c} slug={slug} isOwner={isOwner} names={names} />)}
      </div>
    </div>
  )
}

function ClassCard({ c, slug, isOwner, names }: { c: ClassItem; slug: string; isOwner: boolean; names: Map<string, string> }) {
  const act = useAction(slug)
  const confirm = useConfirm()
  const full = c.seatsLeft === 0
  const hue = hueOf(c.subject || c.title)

  return (
    <Card className="animate-rise flex flex-col overflow-hidden transition hover:shadow-pop">
      <div className="h-1.5" style={{ background: `linear-gradient(90deg, oklch(0.68 0.17 ${hue}), oklch(0.55 0.2 ${(hue + 50) % 360}))` }} />
      <div className="flex flex-1 flex-col gap-4 p-5">
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 className="text-lg font-bold leading-tight tracking-tight">{c.title}</h2>
            <p className="mt-1 flex flex-wrap items-center gap-1.5">
              {c.yearLabel && <Badge tone="primary">{c.yearLabel}</Badge>}
              {c.subject && <Badge>{c.subject}</Badge>}
              {isOwner && c.yearLevel === null && (
                <Link to={`${base(slug)}/classes/${c.id}/edit`} className="rounded-full"><Badge tone="warning">Set year</Badge></Link>
              )}
            </p>
            <p className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted-foreground">
              <span className="inline-flex items-center gap-1"><Clock className="size-3.5" />{c.dayOfWeek}s {to12h(c.startTime)}</span>
              <span>{c.durationMinutes} min</span>
              {c.room && <span className="inline-flex items-center gap-1" title={c.venueAddress ?? undefined}><MapPin className="size-3.5" />{c.room}</span>}
            </p>
          </div>
          <Badge tone={full ? 'danger' : c.seatsLeft <= 2 ? 'warning' : 'success'} className="shrink-0">
            {full ? 'Full' : `${c.seatsLeft} left`}
          </Badge>
        </div>

        <div className="flex items-start gap-3 rounded-xl bg-muted/50 p-3">
          <Avatar name={c.teacherName} size={36} />
          <div className="min-w-0">
            <p className="text-sm font-semibold">{c.teacherName}</p>
            {c.teacherBio && <p className="line-clamp-2 text-xs text-muted-foreground">{c.teacherBio}</p>}
          </div>
        </div>

        <div>
          <div className="mb-1.5 flex items-center justify-between text-xs">
            <span className="inline-flex items-center gap-1 font-medium text-muted-foreground"><Users className="size-3.5" />{c.enrolled} of {c.capacity} seats filled</span>
            {c.waitlistCount > 0 && <span className="font-semibold text-warning-soft-foreground">{c.waitlistCount} waiting</span>}
          </div>
          <CapacityBar filled={c.enrolled} capacity={c.capacity} />
        </div>

        <div className="flex items-end justify-between border-t pt-4">
          <div>
            <p className="tabular text-2xl font-bold tracking-tight">{money(c.priceCents)}</p>
            <p className="text-xs text-muted-foreground">{c.priceNote}</p>
          </div>
          <p className="text-right text-xs text-muted-foreground">{fmtRange(c.startDate, c.endDate)}<br />Pay the centre directly</p>
        </div>

        {isOwner && (
          <div className="grid grid-cols-2 gap-2">
            <Button asChild variant="outline"><Link to={`${base(slug)}/classes/${c.id}/edit`}><Pencil />Edit class</Link></Button>
            <Button asChild variant="soft"><Link to={`${base(slug)}/teach/${c.id}`}><NotebookPen />Lessons</Link></Button>
          </div>
        )}

        {!isOwner && c.mine.length > 0 && (
          <ul className="space-y-2">
            {c.mine.map(m => {
              const kid = names.get(m.studentId) ?? 'Your child'
              return (
                <li key={m.studentId} className="flex items-center gap-3 rounded-xl border p-3">
                  <Avatar name={kid} size={32} />
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold">{kid}</p>
                    {m.state === 'enrolled' && <p className="flex items-center gap-1 text-xs font-medium text-success-soft-foreground"><Check className="size-3" />Enrolled</p>}
                    {m.state === 'waitlisted' && <p className="text-xs font-medium text-warning-soft-foreground">On the waitlist</p>}
                    {m.state === 'offered' && <p className="flex items-center gap-1 text-xs font-medium text-primary-soft-foreground"><Sparkles className="size-3" />Seat offered{m.offerExpiresAt ? ` until ${fmtDateTime(m.offerExpiresAt)}` : ''}</p>}
                  </div>
                  {m.state === 'none' && !full && (
                    <Button size="sm" loading={act.isPending} onClick={() => act.mutate({ path: `/classes/${c.id}/enrol`, body: { studentId: m.studentId }, success: `${kid} is enrolled in ${c.title}.` })}>Enrol</Button>
                  )}
                  {m.state === 'none' && full && (
                    <Button size="sm" variant="soft" loading={act.isPending} onClick={() => act.mutate({ path: `/classes/${c.id}/waitlist`, body: { studentId: m.studentId }, success: `${kid} is on the ${c.title} waitlist.` })}>Join waitlist</Button>
                  )}
                  {m.state === 'enrolled' && m.enrolmentId && (
                    <Button size="sm" variant="destructive" disabled={act.isPending} onClick={async () => {
                      if (await confirm({ title: `Cancel ${kid}'s place?`, description: `${kid} will be removed from ${c.title}.`, confirmText: 'Cancel place', destructive: true }))
                        act.mutate({ path: `/enrolments/${m.enrolmentId}/cancel`, success: `${kid} was removed from ${c.title}.` })
                    }}>Cancel</Button>
                  )}
                  {m.state === 'waitlisted' && m.waitlistId && (
                    <Button size="sm" variant="outline" disabled={act.isPending} onClick={() => act.mutate({ path: `/waitlist/${m.waitlistId}/leave`, success: `${kid} left the ${c.title} waitlist.` })}>Leave</Button>
                  )}
                  {m.state === 'offered' && m.waitlistId && (
                    <Button size="sm" loading={act.isPending} onClick={() => act.mutate({ path: `/waitlist/${m.waitlistId}/accept`, success: `${kid} is enrolled in ${c.title}.` })}>Accept</Button>
                  )}
                </li>
              )
            })}
          </ul>
        )}
      </div>
    </Card>
  )
}
