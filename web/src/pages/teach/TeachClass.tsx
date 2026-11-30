import { useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, ArrowLeft, BookOpen, CalendarDays, ClipboardCheck, Clock, FilePlus2, MapPin, NotebookPen, Paperclip, Plus, Users } from 'lucide-react'
import { api, fmtDateTime, to12h, upload, type HomeworkItem, type TeachClassDetail } from '../../api'
import { base, tq, useSlug } from '../../hooks'
import { Avatar, Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, inputCls, textareaCls, useConfirm, useToast } from '../../ui'
import { AttachmentLink, HomeworkCard, TopicList, TopicProgressBar } from '../../teaching'
import { cn } from '../../lib/utils'

type Tab = 'students' | 'homework' | 'curriculum' | 'lessons'
const tabs: { key: Tab; label: string; icon: typeof Users }[] = [
  { key: 'students', label: 'Students', icon: Users },
  { key: 'homework', label: 'Homework', icon: NotebookPen },
  { key: 'curriculum', label: 'Curriculum', icon: BookOpen },
  { key: 'lessons', label: 'Lessons', icon: CalendarDays },
]

export const useTeachClass = (slug: string, id: string) =>
  useQuery({ queryKey: tq(slug, 'teach', 'class', id), queryFn: () => api<TeachClassDetail>(`/c/${slug}/teach/classes/${id}`) })

export default function TeachClass() {
  const slug = useSlug()
  const { id } = useParams() as { id: string }
  const nav = useNavigate()
  const [params, setParams] = useSearchParams()
  const tab = (params.get('tab') as Tab) || 'students'
  const q = useTeachClass(slug, id)

  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const d = q.data!
  const c = d.class

  return (
    <div className="space-y-5">
      <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
      <PageTitle sub={<span className="flex flex-wrap items-center gap-x-3">
        <span className="inline-flex items-center gap-1"><Clock className="size-4" />{c.dayOfWeek}s {to12h(c.startTime)}, {c.durationMinutes} min</span>
        {c.room && <span className="inline-flex items-center gap-1"><MapPin className="size-4" />{c.room}</span>}
        <span>Week {Math.max(1, c.currentWeek)} of {c.totalWeeks}</span>
      </span>}>
        {c.title}
      </PageTitle>

      <div className="-mx-4 overflow-x-auto px-4" role="tablist" aria-label="Class sections">
        <div className="flex w-max gap-1 rounded-xl bg-muted p-1">
          {tabs.map(t => (
            <button key={t.key} role="tab" aria-selected={tab === t.key} onClick={() => setParams({ tab: t.key }, { replace: true })}
              className={cn('inline-flex items-center gap-1.5 rounded-lg px-3 py-2 text-sm font-semibold transition',
                tab === t.key ? 'bg-card text-foreground shadow-sm' : 'text-muted-foreground hover:text-foreground')}>
              <t.icon className="size-4" />{t.label}
              {t.key === 'lessons' && c.pendingWrapUps > 0 && <Badge tone="warning" className="ml-0.5 px-1.5 py-0">{c.pendingWrapUps}</Badge>}
            </button>
          ))}
        </div>
      </div>

      {tab === 'students' && <Students d={d} />}
      {tab === 'homework' && <HomeworkTab d={d} slug={slug} />}
      {tab === 'curriculum' && <CurriculumTab d={d} slug={slug} />}
      {tab === 'lessons' && <Lessons d={d} slug={slug} />}
    </div>
  )
}

function Students({ d }: { d: TeachClassDetail }) {
  if (d.roster.length === 0) return <Empty title="No students enrolled yet" icon={Users} />
  return (
    <div className="grid gap-3 md:grid-cols-2">
      {d.roster.map(s => {
        const marked = s.present + s.late + s.absent
        return (
          <Card key={s.studentId} className="animate-rise p-4">
            <div className="flex items-center gap-3">
              <Avatar name={s.firstName} size={44} />
              <div className="min-w-0 flex-1">
                <p className="flex items-center gap-2 font-semibold">{s.firstName}{s.yearLevel && <Badge tone="primary">{s.yearLevel}</Badge>}</p>
                <p className="truncate text-sm text-muted-foreground">{s.parentFirstNames ? `Parent: ${s.parentFirstNames}` : 'No parent linked'}</p>
              </div>
              <div className="text-right text-xs">
                <p className="tabular font-semibold">{marked === 0 ? 'No lessons marked' : `${Math.round(((s.present + s.late) / marked) * 100)}% attended`}</p>
                {marked > 0 && <p className="text-muted-foreground">{s.present} present · {s.late} late · {s.absent} absent</p>}
              </div>
            </div>
            {s.notes && (
              <p className="mt-3 flex items-start gap-2 rounded-lg bg-warning-soft px-3 py-2 text-sm text-warning-soft-foreground">
                <AlertTriangle className="mt-0.5 size-4 shrink-0" />{s.notes}
              </p>
            )}
          </Card>
        )
      })}
    </div>
  )
}

// ---------------- Homework ----------------

function HomeworkTab({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const [adding, setAdding] = useState(d.homework.length === 0)
  const [editing, setEditing] = useState<string | null>(null)
  const confirm = useConfirm()
  const qc = useQueryClient()
  const toast = useToast()
  const refresh = () => qc.invalidateQueries({ queryKey: ['t', slug] })
  const remove = useMutation({
    mutationFn: (id: string) => api<{ message: string }>(`/c/${slug}/teach/homework/${id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete', 'error'),
  })

  return (
    <div className="space-y-4">
      {adding
        ? <HomeworkForm slug={slug} seriesId={d.class.id} families={d.roster.length} onDone={() => setAdding(false)} />
        : <Button onClick={() => setAdding(true)}><Plus />Set homework</Button>}
      {d.homework.length === 0 && !adding && <Empty title="No homework yet" icon={NotebookPen} />}
      {d.homework.map(h => editing === h.id
        ? <HomeworkForm key={h.id} slug={slug} seriesId={d.class.id} existing={h} onDone={() => setEditing(null)} />
        : <HomeworkCard key={h.id} h={h} slug={slug} onEdit={() => setEditing(h.id)}
            onDelete={async () => {
              if (await confirm({ title: `Delete "${h.title}"?`, description: 'Families will no longer see it, and its files are deleted.', confirmText: 'Delete', destructive: true }))
                remove.mutate(h.id)
            }} />)}
    </div>
  )
}

/** Create or edit homework. PDFs are uploaded after the homework is saved (each up to 10 MB). */
export function HomeworkForm({ slug, seriesId, existing, families, onDone }: {
  slug: string; seriesId: string; existing?: HomeworkItem; families?: number; onDone: () => void
}) {
  const qc = useQueryClient()
  const toast = useToast()
  const fileInput = useRef<HTMLInputElement>(null)
  const [f, setF] = useState({ title: existing?.title ?? '', instructions: existing?.instructions ?? '', dueDate: existing?.dueDate ?? '' })
  const [files, setFiles] = useState<File[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)

  const removeFile = useMutation({
    mutationFn: (id: string) => api(`/c/${slug}/teach/attachments/${id}/delete`, { method: 'POST', body: {} }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['t', slug] }),
  })

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true); setError(null)
    try {
      const body = { title: f.title, instructions: f.instructions || null, dueDate: f.dueDate || null }
      const id = existing
        ? (await api(`/c/${slug}/teach/homework/${existing.id}`, { method: 'PUT', body }), existing.id)
        : (await api<string>(`/c/${slug}/teach/classes/${seriesId}/homework`, { method: 'POST', body }))
      for (const file of files) await upload(`/c/${slug}/teach/homework/${id}/attachments`, file)
      toast(existing ? 'Homework updated.' : `Homework posted${families ? ` to ${families} famil${families === 1 ? 'y' : 'ies'}` : ''}.`)
      qc.invalidateQueries({ queryKey: ['t', slug] })
      onDone()
    } catch (err) {
      setError(err)
      qc.invalidateQueries({ queryKey: ['t', slug] })   // the homework may be saved even if an upload failed
    } finally { setBusy(false) }
  }

  const tooBig = files.find(x => x.size > 10 * 1024 * 1024)
  return (
    <Card className="animate-rise p-5">
      <form onSubmit={submit} className="space-y-4">
        <h3 className="font-semibold">{existing ? 'Edit homework' : 'Set homework'}</h3>
        <Field label="Title"><input className={inputCls} required maxLength={200} value={f.title} onChange={e => setF({ ...f, title: e.target.value })} placeholder="Fractions worksheet" /></Field>
        <Field label="Instructions (optional)">
          <textarea className={textareaCls} rows={4} maxLength={8000} value={f.instructions} onChange={e => setF({ ...f, instructions: e.target.value })}
            placeholder="Complete questions 1–10. Show your working." />
        </Field>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Due (optional)"><input className={inputCls} type="date" value={f.dueDate} onChange={e => setF({ ...f, dueDate: e.target.value })} /></Field>
          <Field label="PDF files (optional)" hint="Up to 5 PDFs, 10 MB each">
            <input ref={fileInput} type="file" accept="application/pdf,.pdf" multiple className="sr-only" onChange={e => setFiles([...files, ...Array.from(e.target.files ?? [])])} />
            <Button type="button" variant="outline" className="w-full" onClick={() => fileInput.current?.click()}><FilePlus2 />Choose PDFs</Button>
          </Field>
        </div>
        {(files.length > 0 || (existing?.attachments.length ?? 0) > 0) && (
          <div className="flex flex-wrap gap-2">
            {existing?.attachments.map(a => <AttachmentLink key={a.id} slug={slug} a={a} onRemove={() => removeFile.mutate(a.id)} />)}
            {files.map((x, i) => (
              <span key={i} className={cn('inline-flex items-center gap-1.5 rounded-lg border border-dashed px-2.5 py-1.5 text-sm', x.size > 10 * 1024 * 1024 && 'border-danger text-danger-soft-foreground')}>
                <Paperclip className="size-4" />{x.name}
                <button type="button" aria-label={`Remove ${x.name}`} className="text-muted-foreground hover:text-foreground" onClick={() => setFiles(files.filter((_, j) => j !== i))}>×</button>
              </span>
            ))}
          </div>
        )}
        {tooBig && <p className="text-sm text-danger-soft-foreground">{tooBig.name} is larger than 10 MB.</p>}
        {error !== null && <ErrorBox error={error} />}
        <div className="flex gap-2">
          <Button type="submit" loading={busy} disabled={!!tooBig}>{existing ? 'Save' : 'Post homework'}</Button>
          <Button type="button" variant="ghost" onClick={onDone}>Cancel</Button>
        </div>
        {!existing && <p className="text-xs text-muted-foreground">Parents of every enrolled student get an alert and can open the files.</p>}
      </form>
    </Card>
  )
}

// ---------------- Curriculum ----------------

function CurriculumTab({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const [choice, setChoice] = useState('')
  const assign = useMutation({
    mutationFn: (curriculumId: string | null) => api<{ message: string }>(`/c/${slug}/teach/classes/${d.class.id}/curriculum`, { method: 'POST', body: { curriculumId } }),
    onSuccess: r => { toast(r.message); qc.invalidateQueries({ queryKey: ['t', slug] }) },
    onError: e => toast(e instanceof Error ? e.message : 'Could not change the curriculum', 'error'),
  })
  const cur = d.curriculum
  const newLink = `${base(slug)}/curricula/new?assignTo=${d.class.id}`

  const picker = (
    <div className="flex flex-col gap-2 sm:flex-row">
      <select className={inputCls} value={choice} onChange={e => setChoice(e.target.value)} aria-label="Choose a curriculum">
        <option value="">{d.assignableCurricula.length ? 'Choose a curriculum…' : 'No curricula yet'}</option>
        {d.assignableCurricula.filter(o => o.id !== cur?.id).map(o => <option key={o.id} value={o.id}>{o.title} ({o.teacherName})</option>)}
      </select>
      <Button disabled={!choice} loading={assign.isPending} onClick={() => assign.mutate(choice)}>Use for this class</Button>
      <Button asChild variant="outline"><Link to={newLink}><Plus />New</Link></Button>
    </div>
  )

  if (!cur) return (
    <Card className="animate-rise space-y-4 p-5">
      <div>
        <h3 className="font-semibold">Choose a curriculum</h3>
        <p className="text-sm text-muted-foreground">A curriculum is your list of topics for the term. Progress is tracked for this class after each lesson, and parents can see it.</p>
      </div>
      {picker}
    </Card>
  )

  return (
    <div className="space-y-4">
      <Card className="animate-rise p-5">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h3 className="text-lg font-bold tracking-tight">{cur.title}</h3>
            <p className="text-sm text-muted-foreground">
              {cur.covered} covered · {cur.partial} in progress · {cur.total - cur.covered - cur.partial} to go
            </p>
          </div>
          {cur.canEdit && <Button asChild size="sm" variant="outline"><Link to={`${base(slug)}/curricula/${cur.id}`}>Edit topics</Link></Button>}
        </div>
        <TopicProgressBar covered={cur.covered} partial={cur.partial} total={cur.total} className="mt-4" />
        {cur.behind > 0
          ? <p className="mt-3 flex items-center gap-1.5 text-sm font-medium text-warning-soft-foreground"><AlertTriangle className="size-4" />{cur.behind} topic{cur.behind === 1 ? ' is' : 's are'} behind the plan for week {Math.max(1, d.class.currentWeek)}</p>
          : <p className="mt-3 text-sm font-medium text-success-soft-foreground">On track for week {Math.max(1, d.class.currentWeek)}</p>}
      </Card>
      <Card className="animate-rise px-5 py-2"><TopicList topics={cur.topics} currentWeek={d.class.currentWeek} /></Card>
      <Card className="animate-rise space-y-3 p-5">
        <h3 className="text-sm font-semibold">Use a different curriculum</h3>
        {picker}
        <Button variant="ghost" size="sm" disabled={assign.isPending} onClick={() => assign.mutate(null)}>Remove curriculum from this class</Button>
      </Card>
    </div>
  )
}

// ---------------- Lessons ----------------

function Lessons({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const past = d.sessions.filter(s => s.isPast).reverse()
  const next = d.sessions.filter(s => !s.isPast)
  const Row = ({ s }: { s: TeachClassDetail['sessions'][number] }) => (
    <li className="flex items-center gap-3 py-3">
      <span className={cn('grid size-9 shrink-0 place-items-center rounded-full',
        s.status === 'Cancelled' ? 'bg-muted text-muted-foreground' : s.wrappedUp ? 'bg-success-soft text-success-soft-foreground' : s.isPast ? 'bg-warning-soft text-warning-soft-foreground' : 'bg-primary-soft text-primary-soft-foreground')}>
        {s.wrappedUp ? <ClipboardCheck className="size-4" /> : <CalendarDays className="size-4" />}
      </span>
      <div className="min-w-0 flex-1">
        <p className="text-sm font-semibold">{fmtDateTime(s.startsAt)}</p>
        <p className="text-xs text-muted-foreground">{s.status === 'Cancelled' ? 'Cancelled' : s.wrappedUp ? 'Wrapped up' : s.isPast ? 'Not wrapped up yet' : 'Upcoming'}</p>
      </div>
      {s.isPast && s.status !== 'Cancelled' && (
        <Button asChild size="sm" variant={s.wrappedUp ? 'outline' : 'default'}>
          <Link to={`${base(slug)}/teach/${d.class.id}/lessons/${s.sessionId}`}>{s.wrappedUp ? 'Edit' : 'Wrap up'}</Link>
        </Button>
      )}
    </li>
  )
  return (
    <div className="grid gap-5 lg:grid-cols-2">
      <Card className="animate-rise px-5 py-3">
        <h3 className="py-2 font-semibold">Past lessons</h3>
        {past.length === 0 ? <p className="pb-3 text-sm text-muted-foreground">No lessons yet.</p> : <ul className="divide-y">{past.map(s => <Row key={s.sessionId} s={s} />)}</ul>}
      </Card>
      <Card className="animate-rise px-5 py-3">
        <h3 className="py-2 font-semibold">Coming up</h3>
        {next.length === 0 ? <p className="pb-3 text-sm text-muted-foreground">No more lessons this term.</p> : <ul className="divide-y">{next.slice(0, 12).map(s => <Row key={s.sessionId} s={s} />)}</ul>}
      </Card>
    </div>
  )
}
