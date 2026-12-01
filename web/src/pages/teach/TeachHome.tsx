import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { BookOpen, CalendarCheck, ClipboardCheck, Clock, MapPin, Users } from 'lucide-react'
import { api, dayParts, fmtDateTime, fmtTime, greeting, to12h, type TeachClass, type TeachOverview, firstName } from '../../api'
import { base, tq, useMe, useSlug } from '../../hooks'
import { Badge, Button, Card, Empty, ErrorBox, Loading, PageTitle } from '../../ui'
import { TopicProgressBar } from '../../teaching'

export const useOverview = (slug: string) =>
  useQuery({ queryKey: tq(slug, 'teach', 'overview'), queryFn: () => api<TeachOverview>(`/centre/${slug}/teach/overview`) })

/** Teacher "Today": lessons waiting for a wrap-up, then the next 7 days. */
export default function TeachHome() {
  const slug = useSlug()
  const me = useMe()
  const q = useOverview(slug)
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const { needsWrapUp, upcoming, classes } = q.data!

  return (
    <div className="space-y-6">
      <PageTitle sub="Wrap up each lesson in a minute: attendance, topics covered, a note and homework.">
        {greeting()}, {firstName(me.data?.name ?? '')}
      </PageTitle>

      {classes.length === 0 && <Empty title="No classes yet" icon={BookOpen} hint="Your centre owner assigns classes to you. They will appear here." />}

      {needsWrapUp.length > 0 && (
        <section>
          <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight">
            <ClipboardCheck className="size-5 text-warning-soft-foreground" />Waiting for a wrap-up <Badge tone="warning">{needsWrapUp.length}</Badge>
          </h2>
          <div className="grid gap-3 md:grid-cols-2">
            {needsWrapUp.map(s => (
              <Card key={s.sessionId} className="animate-rise flex items-center gap-3 border-warning-soft-foreground/30 p-4">
                <div className="min-w-0 flex-1">
                  <p className="truncate font-semibold">{s.classTitle}</p>
                  <p className="text-sm text-muted-foreground">{fmtDateTime(s.startsAt)}</p>
                </div>
                <Button asChild size="sm"><Link to={`${base(slug)}/teach/${s.seriesId}/lessons/${s.sessionId}`}>Wrap up</Link></Button>
              </Card>
            ))}
          </div>
        </section>
      )}

      <section>
        <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight"><CalendarCheck className="size-5 text-primary" />Next 7 days</h2>
        {upcoming.length === 0 && classes.length > 0 && <p className="text-sm text-muted-foreground">No lessons in the next week.</p>}
        <div className="space-y-3">
          {upcoming.map(s => {
            const p = dayParts(s.startsAt)
            const started = new Date(s.startsAt) <= new Date()
            return (
              <Card key={s.sessionId} className="animate-rise flex items-center gap-4 p-4">
                <div className="grid size-14 shrink-0 place-items-center rounded-xl bg-primary-soft text-center leading-none text-primary-soft-foreground">
                  <span><span className="block text-[10px] font-bold uppercase tracking-wider">{p.dow}</span><span className="tabular block text-xl font-bold">{p.day}</span><span className="block text-[10px] font-semibold uppercase">{p.mon}</span></span>
                </div>
                <div className="min-w-0 flex-1">
                  <p className="truncate font-semibold">{s.classTitle}</p>
                  <p className="flex flex-wrap items-center gap-x-3 text-sm text-muted-foreground">
                    <span className="inline-flex items-center gap-1"><Clock className="size-3.5" />{fmtTime(s.startsAt)}</span>
                    {s.room && <span className="inline-flex items-center gap-1"><MapPin className="size-3.5" />{s.room}</span>}
                  </p>
                </div>
                {started
                  ? <Button asChild size="sm" variant={s.wrappedUp ? 'outline' : 'default'}><Link to={`${base(slug)}/teach/${s.seriesId}/lessons/${s.sessionId}`}>{s.wrappedUp ? 'Edit wrap-up' : 'Wrap up'}</Link></Button>
                  : <Button asChild size="sm" variant="outline"><Link to={`${base(slug)}/teach/${s.seriesId}`}>Open class</Link></Button>}
              </Card>
            )
          })}
        </div>
      </section>
    </div>
  )
}

/** "My classes": one card per class with roster size and curriculum progress. */
export function MyClasses() {
  const slug = useSlug()
  const q = useOverview(slug)
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  return (
    <div className="space-y-5">
      <PageTitle sub="Students, homework, curriculum progress and lessons for each class you teach.">My classes</PageTitle>
      {q.data!.classes.length === 0 && <Empty title="No classes yet" icon={BookOpen} hint="Your centre owner assigns classes to you." />}
      <div className="grid gap-5 md:grid-cols-2">{q.data!.classes.map(c => <TeachClassCard key={c.id} c={c} slug={slug} />)}</div>
    </div>
  )
}

export function TeachClassCard({ c, slug }: { c: TeachClass; slug: string }) {
  return (
    <Link to={`${base(slug)}/teach/${c.id}`} className="group block rounded-2xl outline-none focus-visible:ring-4 focus-visible:ring-ring/30">
      <Card className="animate-rise flex h-full flex-col gap-4 p-5 transition group-hover:shadow-pop">
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 className="text-lg font-bold leading-tight tracking-tight">{c.title}</h2>
            <p className="mt-1 flex flex-wrap items-center gap-x-3 text-sm text-muted-foreground">
              <span className="inline-flex items-center gap-1"><Clock className="size-3.5" />{c.dayOfWeek}s {to12h(c.startTime)}</span>
              {c.room && <span className="inline-flex items-center gap-1"><MapPin className="size-3.5" />{c.room}</span>}
              <span className="inline-flex items-center gap-1"><Users className="size-3.5" />{c.enrolled} students</span>
            </p>
          </div>
          {c.pendingWrapUps > 0 && <Badge tone="warning" className="shrink-0">{c.pendingWrapUps} to wrap up</Badge>}
        </div>
        <div className="mt-auto">
          {c.curriculumTitle ? (
            <>
              <div className="mb-1.5 flex items-center justify-between text-xs">
                <span className="truncate font-medium text-muted-foreground">{c.curriculumTitle}</span>
                <span className="tabular shrink-0 font-semibold">{c.topicsCovered} of {c.topicsTotal} topics</span>
              </div>
              <TopicProgressBar covered={c.topicsCovered} total={c.topicsTotal} />
            </>
          ) : <p className="text-xs text-muted-foreground">No curriculum yet. Open the class to choose or create one.</p>}
          <p className="mt-2 text-xs text-muted-foreground">Week {Math.max(1, c.currentWeek)} of {c.totalWeeks}{c.nextSessionAt ? ` · next ${fmtDateTime(c.nextSessionAt)}` : ''}</p>
        </div>
      </Card>
    </Link>
  )
}
