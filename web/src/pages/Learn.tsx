import { useNavigate, useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, BookOpen, MessageSquareText, NotebookPen, UserCheck } from 'lucide-react'
import { api, fmtDateTime, type Learning } from '../api'
import { tq, useSlug } from '../hooks'
import { Avatar, Button, Card, Empty, ErrorBox, Loading, PageTitle } from '../ui'
import { HomeworkCard, TopicList, TopicProgressBar } from '../teaching'

export const useLearning = (slug: string) =>
  useQuery({ queryKey: tq(slug, 'learning'), queryFn: () => api<Learning[]>(`/c/${slug}/learning`) })

/** Parent view of one child's class: homework (with PDFs), curriculum progress, shared lesson notes, attendance. */
export default function Learn() {
  const slug = useSlug()
  const nav = useNavigate()
  const { seriesId, studentId } = useParams() as { seriesId: string; studentId: string }
  const q = useLearning(slug)
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const l = q.data!.find(x => x.seriesId === seriesId && x.studentId === studentId)
  if (!l) return <ErrorBox error={new Error('This class is not available. Your child may no longer be enrolled.')} />
  const marked = l.present + l.late + l.absent

  return (
    <div className="mx-auto max-w-3xl space-y-5">
      <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
      <PageTitle sub={`${l.studentName} · with ${l.teacherName}`}>{l.classTitle}</PageTitle>

      <div className="grid gap-4 sm:grid-cols-2">
        <Card className="animate-rise p-4">
          <p className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-muted-foreground"><BookOpen className="size-4" />Progress</p>
          {l.curriculum ? (
            <>
              <p className="tabular mt-2 text-2xl font-bold">{l.curriculum.covered} of {l.curriculum.total} topics</p>
              <TopicProgressBar covered={l.curriculum.covered} total={l.curriculum.total} className="mt-2" />
              <p className="mt-1.5 text-xs text-muted-foreground">Week {Math.max(1, l.curriculum.currentWeek)} of {l.curriculum.totalWeeks}</p>
            </>
          ) : <p className="mt-2 text-sm text-muted-foreground">The teacher has not shared a topic plan yet.</p>}
        </Card>
        <Card className="animate-rise p-4">
          <p className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-muted-foreground"><UserCheck className="size-4" />Attendance</p>
          {marked ? (
            <>
              <p className="tabular mt-2 text-2xl font-bold">{Math.round(((l.present + l.late) / marked) * 100)}%</p>
              <p className="text-xs text-muted-foreground">{l.present} present · {l.late} late · {l.absent} absent</p>
            </>
          ) : <p className="mt-2 text-sm text-muted-foreground">No lessons marked yet.</p>}
        </Card>
      </div>

      <section>
        <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight"><NotebookPen className="size-5 text-primary" />Homework</h2>
        {l.homework.length === 0 ? <Empty title="No homework yet" icon={NotebookPen} /> : (
          <div className="space-y-3">{l.homework.map(h => <HomeworkCard key={h.id} h={h} slug={slug} />)}</div>
        )}
      </section>

      {l.notes.length > 0 && (
        <section>
          <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight"><MessageSquareText className="size-5 text-primary" />From the teacher</h2>
          <div className="space-y-3">
            {l.notes.map((n, i) => (
              <Card key={i} className="animate-rise flex gap-3 p-4">
                <Avatar name={l.teacherName} size={36} />
                <div className="min-w-0">
                  <p className="text-xs text-muted-foreground">{l.teacherName} · lesson on {fmtDateTime(n.sessionStartsAt)}</p>
                  <p className="mt-1 whitespace-pre-wrap text-sm leading-relaxed">{n.note}</p>
                </div>
              </Card>
            ))}
          </div>
        </section>
      )}

      {l.curriculum && (
        <section>
          <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight"><BookOpen className="size-5 text-primary" />{l.curriculum.title}</h2>
          <Card className="animate-rise px-5 py-2"><TopicList topics={l.curriculum.topics} /></Card>
        </section>
      )}
    </div>
  )
}
