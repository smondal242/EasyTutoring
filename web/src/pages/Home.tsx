import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { BookOpen, CalendarX2, Clock, Gauge, Hourglass, MapPin, Plus, Sparkles, TrendingUp, Wallet, X } from 'lucide-react'
import { api, dayKey, dayParts, fmtDateTime, fmtTime, greeting, money, to12h, type Analytics, type CalendarItem, type Student, firstName } from '../api'
import { useAction } from '../actions'
import { base, tq, useMe, useSlug } from '../hooks'
import { Avatar, Badge, Button, Card, CapacityBar, Empty, ErrorBox, Loading, PageTitle, StatTile, useConfirm } from '../ui'
import TeachHome from './teach/TeachHome'
import { useLearning } from './Learn'

export default function Home() {
  const slug = useSlug()
  const me = useMe()
  const role = me.data?.tenants.find(t => t.slug === slug)?.role
  return role === 'Owner' ? <OwnerToday /> : role === 'Teacher' ? <TeachHome /> : <ParentHome />
}

// ---------------- Parent: "what are my kids booked into" ----------------
function ParentHome() {
  const slug = useSlug()
  const me = useMe()
  const act = useAction(slug)
  const confirm = useConfirm()
  const students = useQuery({ queryKey: tq(slug, 'students'), queryFn: () => api<Student[]>(`/centre/${slug}/students`) })
  const learning = useLearning(slug)
  const weekAgo = Date.now() - 7 * 86400_000
  const newHomework = (studentId: string, seriesId: string) =>
    learning.data?.find(l => l.studentId === studentId && l.seriesId === seriesId)?.homework.filter(h => new Date(h.createdAt).getTime() > weekAgo).length ?? 0

  if (students.isLoading) return <Loading />
  if (students.error) return <ErrorBox error={students.error} />
  const kids = students.data ?? []

  return (
    <div className="space-y-5">
      <PageTitle sub="Everything your children are booked into, in one place."
        action={<Button asChild variant="soft" className="hidden sm:inline-flex"><Link to={`${base(slug)}/classes`}><Plus />Browse classes</Link></Button>}>
        {greeting()}, {firstName(me.data?.name ?? '')}
      </PageTitle>

      {kids.length === 0 && <Empty title="No children linked yet" hint="Your centre adds your children to your account." />}

      <div className="grid gap-5 md:grid-cols-2">
        {kids.map(k => (
          <Card key={k.id} className="animate-rise overflow-hidden">
            <div className="flex items-center gap-3 border-b bg-muted/40 p-4">
              <Avatar name={k.firstName} size={48} />
              <div className="min-w-0 flex-1">
                <h2 className="truncate text-lg font-bold leading-tight">{k.firstName}</h2>
                <p className="text-sm text-muted-foreground">{k.enrolments.length} class{k.enrolments.length === 1 ? '' : 'es'}</p>
              </div>
              {k.yearLevel && <Badge tone="primary">{k.yearLevel}</Badge>}
            </div>

            <div className="space-y-3 p-4">
              {k.waitlist.filter(w => w.status === 'Offered').map(w => (
                <div key={w.waitlistId} className="rounded-xl bg-gradient-to-br from-warning-soft to-primary-soft p-4 ring-1 ring-amber-400/40">
                  <p className="flex items-center gap-2 font-semibold text-foreground"><Sparkles className="size-4 text-amber-500" />A seat opened in {w.title}</p>
                  <p className="mt-0.5 text-sm text-muted-foreground">Accept before {w.offerExpiresAt ? fmtDateTime(w.offerExpiresAt) : 'the deadline'} or it passes to the next family.</p>
                  <div className="mt-3 flex gap-2">
                    <Button size="sm" loading={act.isPending} onClick={() => act.mutate({ path: `/waitlist/${w.waitlistId}/accept`, success: `${k.firstName} is enrolled in ${w.title}.` })}>Accept seat</Button>
                    <Button size="sm" variant="outline" disabled={act.isPending} onClick={() => act.mutate({ path: `/waitlist/${w.waitlistId}/leave`, success: `You declined the seat in ${w.title}.` })}>No thanks</Button>
                  </div>
                </div>
              ))}

              {k.enrolments.length === 0 && <p className="py-2 text-sm text-muted-foreground">Not enrolled in any classes yet.</p>}
              {k.enrolments.map(e => (
                <div key={e.enrolmentId} className="group flex items-center gap-3 rounded-xl border p-3 transition hover:bg-muted/50">
                  <div className="grid size-12 shrink-0 place-items-center rounded-xl bg-primary-soft text-center leading-none text-primary-soft-foreground">
                    <span><span className="block text-[10px] font-bold uppercase">{e.dayOfWeek.slice(0, 3)}</span><span className="tabular text-sm font-bold">{to12h(e.startTime).replace(' ', '')}</span></span>
                  </div>
                  <Link to={`${base(slug)}/learn/${e.seriesId}/${k.id}`} className="min-w-0 flex-1 rounded-md outline-none focus-visible:ring-2 focus-visible:ring-ring/40">
                    <p className="truncate font-semibold">{e.title}</p>
                    <p className="truncate text-sm text-muted-foreground">with {e.teacherName}</p>
                    <p className="mt-1 flex flex-wrap items-center gap-2 text-sm font-semibold text-primary">
                      <span className="group-hover:underline">Homework & progress →</span>
                      {newHomework(k.id, e.seriesId) > 0 && <Badge tone="primary">{newHomework(k.id, e.seriesId)} new</Badge>}
                    </p>
                  </Link>
                  <Button size="sm" variant="ghost" className="text-muted-foreground hover:text-danger-soft-foreground" disabled={act.isPending}
                    onClick={async () => {
                      if (await confirm({ title: `Cancel ${k.firstName}'s place?`, description: `${k.firstName} will be removed from ${e.title}. If there is a waitlist, the seat goes to the next family.`, confirmText: 'Cancel place', destructive: true }))
                        act.mutate({ path: `/enrolments/${e.enrolmentId}/cancel`, success: `${k.firstName} was removed from ${e.title}.` })
                    }}><X />Cancel</Button>
                </div>
              ))}

              {k.waitlist.filter(w => w.status === 'Waiting').map(w => (
                <div key={w.waitlistId} className="flex items-center gap-3 rounded-xl border border-dashed p-3">
                  <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-warning-soft text-warning-soft-foreground"><Hourglass className="size-5" /></span>
                  <div className="min-w-0 flex-1">
                    <p className="truncate font-semibold">{w.title}</p>
                    <p className="text-sm text-muted-foreground">{w.position ? `#${w.position} in the queue` : 'On the waitlist'}</p>
                  </div>
                  <Button size="sm" variant="ghost" disabled={act.isPending} onClick={() => act.mutate({ path: `/waitlist/${w.waitlistId}/leave`, success: `${k.firstName} left the ${w.title} waitlist.` })}>Leave</Button>
                </div>
              ))}
            </div>
          </Card>
        ))}
      </div>

      <Button asChild size="lg" className="w-full sm:hidden"><Link to={`${base(slug)}/classes`}><Plus />Browse classes</Link></Button>
    </div>
  )
}

// ---------------- Owner: "today" dashboard ----------------
function OwnerToday() {
  const slug = useSlug()
  const me = useMe()
  const summary = useQuery({ queryKey: tq(slug, 'analytics'), queryFn: () => api<Analytics>(`/centre/${slug}/analytics/summary`) })
  const from = new Date(Date.now() - 3600_000).toISOString()
  const cal = useQuery({
    queryKey: tq(slug, 'calendar', from.slice(0, 13)),
    queryFn: () => api<CalendarItem[]>(`/centre/${slug}/calendar?from=${encodeURIComponent(from)}&to=${encodeURIComponent(new Date(Date.now() + 14 * 86400_000).toISOString())}`),
  })

  if (summary.isLoading || cal.isLoading) return <Loading />
  if (summary.error || cal.error) return <ErrorBox error={summary.error ?? cal.error} />
  const s = summary.data!
  const days = new Map<string, CalendarItem[]>()
  for (const it of cal.data ?? []) {
    const k = dayKey(it.startsAt)
    days.set(k, [...(days.get(k) ?? []), it])
  }
  const demand = s.classes.filter(c => c.waitlistCount > 0)

  return (
    <div className="space-y-6">
      <PageTitle sub="Here is how your centre looks right now."
        action={<Button asChild className="hidden sm:inline-flex"><Link to={`${base(slug)}/classes/new`}><Plus />New class</Link></Button>}>
        {greeting()}, {firstName(me.data?.name ?? '')}
      </PageTitle>

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatTile icon={Gauge} label="Seats filled" value={`${Math.round(s.fillRate * 100)}%`} sub={`${s.filledSeats} of ${s.totalSeats} seats`}>
          <CapacityBar filled={s.filledSeats} capacity={s.totalSeats} className="mt-3" />
        </StatTile>
        <StatTile icon={Hourglass} tone="warning" label="Waiting" value={String(s.waitingFamilies)} sub={s.outstandingOffers ? `${s.outstandingOffers} offer${s.outstandingOffers === 1 ? '' : 's'} out` : 'families on waitlists'} />
        <StatTile icon={BookOpen} tone="success" label="Active classes" value={String(s.activeClasses)} sub="this term" />
        <StatTile icon={Wallet} tone="success" label="Room to grow" value={money(s.emptySeatValueCents)} sub="if every seat sold" />
      </div>

      {demand.length > 0 && (
        <Card className="animate-rise flex gap-4 border-primary/20 bg-gradient-to-br from-primary-soft to-card p-4">
          <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-primary text-primary-foreground"><TrendingUp className="size-5" /></span>
          <div>
            <p className="font-semibold">Demand is outgrowing capacity</p>
            <p className="mt-0.5 text-sm text-muted-foreground">
              {demand.map(c => `${c.title} (${c.waitlistCount} waiting)`).join(', ')}. Consider opening another session.
            </p>
          </div>
        </Card>
      )}

      <section>
        <h2 className="mb-3 text-lg font-bold tracking-tight">Next two weeks</h2>
        {days.size === 0 && <Empty title="No sessions scheduled" icon={CalendarX2} hint="Create a class to generate its weekly sessions."
          action={<Button asChild><Link to={`${base(slug)}/classes/new`}><Plus />Add a class</Link></Button>} />}
        <div className="space-y-3">
          {[...days.entries()].map(([k, items]) => {
            const p = dayParts(items[0].startsAt)
            return (
              <Card key={k} className="animate-rise flex gap-4 p-4">
                <div className="grid size-14 shrink-0 place-items-center rounded-xl bg-primary-soft text-center leading-none text-primary-soft-foreground">
                  <span><span className="block text-[10px] font-bold uppercase tracking-wider">{p.dow}</span><span className="tabular block text-xl font-bold">{p.day}</span><span className="block text-[10px] font-semibold uppercase">{p.mon}</span></span>
                </div>
                <ul className="min-w-0 flex-1 divide-y">
                  {items.map(i => (
                    <li key={i.sessionId} className="flex items-center gap-3 py-2 first:pt-0 last:pb-0">
                      <span className="tabular flex w-24 shrink-0 items-center gap-1.5 whitespace-nowrap text-sm font-semibold"><Clock className="size-3.5 text-muted-foreground" />{fmtTime(i.startsAt)}</span>
                      <div className="min-w-0 flex-1">
                        <p className="truncate font-medium">{i.title}</p>
                        <p className="flex items-center gap-1 truncate text-sm text-muted-foreground">{i.teacherName}{i.room && <><MapPin className="size-3" />{i.room}</>}</p>
                      </div>
                    </li>
                  ))}
                </ul>
              </Card>
            )
          })}
        </div>
      </section>

      <Button asChild size="lg" className="w-full sm:hidden"><Link to={`${base(slug)}/classes/new`}><Plus />New class</Link></Button>
    </div>
  )
}
