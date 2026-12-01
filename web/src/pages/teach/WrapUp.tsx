import { useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, ArrowLeft, CheckCheck, FilePlus2, Paperclip } from 'lucide-react'
import { api, fmtDateTime, upload, type AttendanceStatus, type WrapUp as WrapUpData } from '../../api'
import { base, tq, useSlug } from '../../hooks'
import { Avatar, Button, Card, ErrorBox, Field, Loading, PageTitle, inputCls, textareaCls, useToast } from '../../ui'
import { HomeworkCard, TopicIcon } from '../../teaching'
import { cn } from '../../lib/utils'

const statuses: { key: AttendanceStatus; label: string; cls: string }[] = [
  { key: 'Present', label: 'Present', cls: 'bg-success-soft text-success-soft-foreground ring-success-soft-foreground/40' },
  { key: 'Late', label: 'Late', cls: 'bg-warning-soft text-warning-soft-foreground ring-warning-soft-foreground/40' },
  { key: 'Absent', label: 'Absent', cls: 'bg-danger-soft text-danger-soft-foreground ring-danger-soft-foreground/40' },
]
type TopicMark = 'Covered' | 'Partial' | null

export default function WrapUp() {
  const slug = useSlug()
  const { sessionId } = useParams() as { id: string; sessionId: string }
  const q = useQuery({ queryKey: tq(slug, 'teach', 'wrap', sessionId), queryFn: () => api<WrapUpData>(`/centre/${slug}/teach/sessions/${sessionId}/wrap-up`) })
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  return <Form d={q.data!} slug={slug} key={q.data!.sessionId} />
}

function Form({ d, slug }: { d: WrapUpData; slug: string }) {
  const nav = useNavigate()
  const qc = useQueryClient()
  const toast = useToast()
  const fileInput = useRef<HTMLInputElement>(null)

  // New lessons default everyone to Present: the teacher only taps the exceptions.
  const [att, setAtt] = useState<Record<string, AttendanceStatus>>(() =>
    Object.fromEntries(d.students.map(s => [s.studentId, s.status ?? 'Present'])))
  const [topics, setTopics] = useState<Record<string, TopicMark>>(() => Object.fromEntries([
    ...d.coveredTopicIds.map(id => [id, 'Covered' as TopicMark]), ...d.partialTopicIds.map(id => [id, 'Partial' as TopicMark])]))
  const [note, setNote] = useState(d.note ?? '')
  const [share, setShare] = useState(d.shareNoteWithParents)
  const [hw, setHw] = useState({ title: '', instructions: '', dueDate: '' })
  const [files, setFiles] = useState<File[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)

  // Topics this lesson can tick: not yet covered by an earlier lesson, plus anything this lesson already ticked.
  const mine = new Set([...d.coveredTopicIds, ...d.partialTopicIds])
  const open = d.topics.filter(t => t.status !== 'Covered' || mine.has(t.id))
  const done = d.topics.filter(t => t.status === 'Covered' && !mine.has(t.id))
  const cycle = (id: string) => setTopics(p => ({ ...p, [id]: p[id] === 'Covered' ? 'Partial' : p[id] === 'Partial' ? null : 'Covered' }))

  async function save() {
    setBusy(true); setError(null)
    try {
      const r = await api<{ homeworkId: string | null; message: string }>(`/centre/${slug}/teach/sessions/${d.sessionId}/wrap-up`, {
        method: 'POST',
        body: {
          attendance: Object.entries(att).map(([studentId, status]) => ({ studentId, status })),
          coveredTopicIds: Object.entries(topics).filter(([, v]) => v === 'Covered').map(([k]) => k),
          partialTopicIds: Object.entries(topics).filter(([, v]) => v === 'Partial').map(([k]) => k),
          note: note || null, shareNoteWithParents: share && !!note.trim(),
          homework: hw.title.trim() ? { title: hw.title, instructions: hw.instructions || null, dueDate: hw.dueDate || null } : null,
        },
      })
      if (r.homeworkId) for (const f of files) await upload(`/centre/${slug}/teach/homework/${r.homeworkId}/attachments`, f)
      toast(r.message)
      qc.invalidateQueries({ queryKey: ['t', slug] })
      nav(`${base(slug)}/teach/${d.seriesId}?tab=lessons`)
    } catch (e) { setError(e) } finally { setBusy(false) }
  }

  const absent = Object.values(att).filter(s => s === 'Absent').length
  return (
    <div className="mx-auto max-w-2xl space-y-5 pb-24">
      <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
      <PageTitle sub={fmtDateTime(d.startsAt)}>{d.wrappedUp ? 'Edit wrap-up' : 'Wrap up'}: {d.classTitle}</PageTitle>

      <Card className="animate-rise p-5">
        <div className="mb-3 flex items-center justify-between gap-3">
          <h2 className="font-semibold">Attendance</h2>
          <Button size="sm" variant="ghost" onClick={() => setAtt(Object.fromEntries(d.students.map(s => [s.studentId, 'Present'])))}><CheckCheck />All present</Button>
        </div>
        {d.students.length === 0 && <p className="text-sm text-muted-foreground">No students enrolled.</p>}
        <ul className="divide-y">
          {d.students.map(s => (
            <li key={s.studentId} className="py-3">
              <div className="flex flex-wrap items-center gap-3">
                <Avatar name={s.firstName} size={36} />
                <p className="min-w-0 flex-1 font-medium">{s.firstName}</p>
                <div className="flex gap-1" role="radiogroup" aria-label={`${s.firstName}'s attendance`}>
                  {statuses.map(o => (
                    <button key={o.key} type="button" role="radio" aria-checked={att[s.studentId] === o.key}
                      onClick={() => setAtt(p => ({ ...p, [s.studentId]: o.key }))}
                      className={cn('h-9 rounded-lg px-3 text-sm font-semibold transition',
                        att[s.studentId] === o.key ? cn(o.cls, 'ring-2') : 'bg-muted text-muted-foreground hover:text-foreground')}>
                      {o.label}
                    </button>
                  ))}
                </div>
              </div>
              {s.notes && <p className="ml-12 mt-1.5 flex items-start gap-1.5 text-xs text-warning-soft-foreground"><AlertTriangle className="mt-0.5 size-3.5 shrink-0" />{s.notes}</p>}
            </li>
          ))}
        </ul>
        {absent > 0 && <p className="mt-2 text-xs text-muted-foreground">{absent} absent.</p>}
      </Card>

      <Card className="animate-rise p-5">
        <h2 className="font-semibold">What you covered</h2>
        {d.topics.length === 0 ? (
          <p className="mt-1 text-sm text-muted-foreground">
            This class has no curriculum yet. <Link className="font-semibold text-primary underline-offset-4 hover:underline" to={`${base(slug)}/teach/${d.seriesId}?tab=curriculum`}>Choose or create one</Link> to track progress.
          </p>
        ) : (
          <>
            <p className="mb-2 text-sm text-muted-foreground">Tap once for covered, twice for partly covered, again to clear.</p>
            <ul className="space-y-1.5">
              {open.map(t => (
                <li key={t.id}>
                  <button type="button" onClick={() => cycle(t.id)} aria-pressed={!!topics[t.id]}
                    className={cn('flex w-full items-center gap-3 rounded-xl border px-3 py-2.5 text-left transition hover:bg-muted/60',
                      topics[t.id] === 'Covered' && 'border-success-soft-foreground/40 bg-success-soft/60',
                      topics[t.id] === 'Partial' && 'border-warning-soft-foreground/40 bg-warning-soft/60')}>
                    <TopicIcon status={topics[t.id] ?? (t.status === 'Partial' && !mine.has(t.id) ? 'Partial' : null)} />
                    <span className="min-w-0 flex-1 text-sm font-medium">{t.title}</span>
                    <span className="shrink-0 text-xs font-semibold text-muted-foreground">
                      {topics[t.id] === 'Covered' ? 'Covered' : topics[t.id] === 'Partial' ? 'Partly' : t.plannedWeek ? `Week ${t.plannedWeek}` : ''}
                    </span>
                  </button>
                </li>
              ))}
            </ul>
            {done.length > 0 && <p className="mt-3 text-xs text-muted-foreground">{done.length} topic{done.length === 1 ? '' : 's'} already covered in earlier lessons.</p>}
          </>
        )}
      </Card>

      <Card className="animate-rise space-y-3 p-5">
        <h2 className="font-semibold">Lesson note</h2>
        <textarea className={textareaCls} rows={3} maxLength={4000} value={note} onChange={e => setNote(e.target.value)}
          placeholder="What went well, what to revisit next time…" aria-label="Lesson note" />
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="size-4 accent-[var(--primary)]" checked={share} onChange={e => setShare(e.target.checked)} disabled={!note.trim()} />
          Share this note with parents
        </label>
      </Card>

      <Card className="animate-rise space-y-4 p-5">
        <div>
          <h2 className="font-semibold">Homework (optional)</h2>
          {d.homework.length > 0 && <p className="text-sm text-muted-foreground">Already set in this lesson:</p>}
        </div>
        {d.homework.map(h => <HomeworkCard key={h.id} h={h} slug={slug} />)}
        <Field label={d.homework.length ? 'Add more homework' : 'Title'}>
          <input className={inputCls} maxLength={200} value={hw.title} onChange={e => setHw({ ...hw, title: e.target.value })} placeholder="Leave empty for no homework" />
        </Field>
        {hw.title.trim() && (
          <>
            <Field label="Instructions"><textarea className={textareaCls} rows={3} value={hw.instructions} onChange={e => setHw({ ...hw, instructions: e.target.value })} /></Field>
            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="Due"><input className={inputCls} type="date" value={hw.dueDate} onChange={e => setHw({ ...hw, dueDate: e.target.value })} /></Field>
              <Field label="PDF files" hint="10 MB each">
                <input ref={fileInput} type="file" accept="application/pdf,.pdf" multiple className="sr-only" onChange={e => setFiles([...files, ...Array.from(e.target.files ?? [])])} />
                <Button type="button" variant="outline" className="w-full" onClick={() => fileInput.current?.click()}><FilePlus2 />Choose PDFs</Button>
              </Field>
            </div>
            {files.length > 0 && <div className="flex flex-wrap gap-2">{files.map((x, i) => (
              <span key={i} className="inline-flex items-center gap-1.5 rounded-lg border border-dashed px-2.5 py-1.5 text-sm"><Paperclip className="size-4" />{x.name}
                <button type="button" aria-label={`Remove ${x.name}`} onClick={() => setFiles(files.filter((_, j) => j !== i))}>×</button></span>))}</div>}
          </>
        )}
      </Card>

      {error !== null && <ErrorBox error={error} />}
      <div className="glass safe-bottom fixed inset-x-0 bottom-16 z-20 border-t p-3 md:bottom-0 md:left-64">
        <div className="mx-auto flex max-w-2xl gap-2">
          <Button size="lg" className="flex-1" loading={busy} onClick={save}>{d.wrappedUp ? 'Save changes' : 'Finish wrap-up'}</Button>
          <Button size="lg" variant="outline" onClick={() => nav(-1)}>Cancel</Button>
        </div>
      </div>
    </div>
  )
}
