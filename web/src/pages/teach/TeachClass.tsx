import { useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, ArrowLeft, BookOpen, CalendarDays, ClipboardCheck, Clock, FilePlus2, FileText, MapPin, Megaphone, NotebookPen, Paperclip, Plus, Send, Trash2, Trophy, Users } from 'lucide-react'
import { api, ago, fmtDateTime, to12h, upload, type HomeworkItem, type HomeworkStatus, type ProgressFlag, type RosterStudent, type TeachClassDetail } from '../../api'
import { base, tq, useSlug } from '../../hooks'
import { Avatar, Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, inputCls, textareaCls, useConfirm, useToast } from '../../ui'
import { AttachmentLink, HomeworkCard, ProgressBadge, TopicList, TopicProgressBar, homeworkStatusMeta, progressMeta } from '../../teaching'
import { cn } from '../../lib/utils'
import { ScoresTab } from './Scores'

type Tab = 'students' | 'homework' | 'scores' | 'curriculum' | 'lessons' | 'messages'
const tabs: { key: Tab; label: string; icon: typeof Users }[] = [
  { key: 'students', label: 'Students', icon: Users },
  { key: 'homework', label: 'Homework', icon: NotebookPen },
  { key: 'scores', label: 'Tests', icon: Trophy },
  { key: 'curriculum', label: 'Curriculum', icon: BookOpen },
  { key: 'lessons', label: 'Lessons', icon: CalendarDays },
  { key: 'messages', label: 'Messages', icon: Megaphone },
]

export const useTeachClass = (slug: string, id: string) =>
  useQuery({ queryKey: tq(slug, 'teach', 'class', id), queryFn: () => api<TeachClassDetail>(`/centre/${slug}/teach/classes/${id}`) })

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

      {tab === 'students' && <Students d={d} slug={slug} />}
      {tab === 'homework' && <HomeworkTab d={d} slug={slug} />}
      {tab === 'scores' && <ScoresTab d={d} slug={slug} />}
      {tab === 'curriculum' && <CurriculumTab d={d} slug={slug} />}
      {tab === 'lessons' && <Lessons d={d} slug={slug} />}
      {tab === 'messages' && <Messages d={d} slug={slug} />}
    </div>
  )
}

function Students({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const [open, setOpen] = useState<string | null>(null)
  if (d.roster.length === 0) return <Empty title="No students enrolled yet" icon={Users} />
  return (
    <div className="grid gap-3 md:grid-cols-2">
      {d.roster.map(s => {
        const marked = s.present + s.late + s.absent
        const hw = s.homeworkDone + s.homeworkLate + s.homeworkMissing
        return (
          <Card key={s.studentId} className="animate-rise p-4">
            <div className="flex items-center gap-3">
              <Avatar name={s.firstName} size={44} />
              <div className="min-w-0 flex-1">
                <p className="flex flex-wrap items-center gap-2 font-semibold">{s.firstName}{s.yearLevel && <Badge tone="primary">{s.yearLevel}</Badge>}</p>
                <p className="truncate text-sm text-muted-foreground">{s.parentFirstNames ? `Parent: ${s.parentFirstNames}` : 'No parent linked'}</p>
              </div>
              {s.progress && <ProgressBadge flag={s.progress.flag} className="shrink-0" />}
            </div>
            <dl className="mt-3 grid grid-cols-2 gap-2 text-xs">
              <div className="rounded-lg bg-muted/60 px-3 py-2">
                <dt className="text-muted-foreground">Attendance</dt>
                <dd className="tabular font-semibold">{marked === 0 ? 'Not marked yet' : `${Math.round(((s.present + s.late) / marked) * 100)}% · ${s.absent} absent`}</dd>
              </div>
              <div className="rounded-lg bg-muted/60 px-3 py-2">
                <dt className="text-muted-foreground">Homework</dt>
                <dd className="tabular font-semibold">{hw === 0 ? 'Not marked yet' : `${s.homeworkDone + s.homeworkLate} of ${hw} in${s.homeworkMissing ? ` · ${s.homeworkMissing} missing` : ''}`}</dd>
              </div>
            </dl>
            {s.notes && (
              <p className="mt-3 flex items-start gap-2 rounded-lg bg-warning-soft px-3 py-2 text-sm text-warning-soft-foreground">
                <AlertTriangle className="mt-0.5 size-4 shrink-0" />{s.notes}
              </p>
            )}
            {s.progress?.comment && open !== s.studentId && (
              <p className="mt-3 text-sm"><span className="text-muted-foreground">{ago(s.progress.createdAt)}{s.progress.shared ? ' · shared with parents' : ' · private'}: </span>{s.progress.comment}</p>
            )}
            {open === s.studentId
              ? <CheckIn s={s} slug={slug} seriesId={d.class.id} onDone={() => setOpen(null)} />
              : (
                <div className="mt-2 flex flex-wrap gap-1">
                  <Button size="sm" variant="ghost" className="-ml-2" onClick={() => setOpen(s.studentId)}>{s.progress ? 'Update progress' : 'Add a progress check-in'}</Button>
                  <Button asChild size="sm" variant="ghost"><Link to={`${base(slug)}/report/${d.class.id}/${s.studentId}`}><FileText />Term report</Link></Button>
                </div>
              )}
          </Card>
        )
      })}
    </div>
  )
}

function CheckIn({ s, slug, seriesId, onDone }: { s: RosterStudent; slug: string; seriesId: string; onDone: () => void }) {
  const qc = useQueryClient()
  const toast = useToast()
  const [flag, setFlag] = useState<ProgressFlag>(s.progress?.flag ?? 'OnTrack')
  const [comment, setComment] = useState('')
  const [share, setShare] = useState(false)
  const save = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/teach/classes/${seriesId}/students/${s.studentId}/progress`,
      { method: 'POST', body: { flag, comment: comment || null, shareWithParents: share } }),
    onSuccess: r => { toast(r.message); qc.invalidateQueries({ queryKey: ['t', slug] }); onDone() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not save', 'error'),
  })
  const needsReason = share && flag === 'NeedsAttention' && !comment.trim()
  return (
    <div className="mt-3 space-y-3 border-t pt-3">
      <div className="flex flex-wrap gap-1.5" role="radiogroup" aria-label={`${s.firstName}'s progress`}>
        {(Object.keys(progressMeta) as ProgressFlag[]).map(k => {
          const m = progressMeta[k]
          return (
            <button key={k} type="button" role="radio" aria-checked={flag === k} onClick={() => setFlag(k)}
              className={cn('inline-flex items-center gap-1.5 rounded-lg px-3 py-2 text-sm font-semibold transition',
                flag === k ? cn(m.cls, 'ring-2 ring-current/30') : 'bg-muted text-muted-foreground hover:text-foreground')}>
              <m.icon className="size-4" />{m.label}
            </button>
          )
        })}
      </div>
      <textarea className={textareaCls} rows={2} maxLength={2000} value={comment} onChange={e => setComment(e.target.value)}
        placeholder={flag === 'NeedsAttention' ? 'What should they work on?' : 'What went well? (optional)'} aria-label="Comment" />
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" className="size-4 accent-[var(--primary)]" checked={share} onChange={e => setShare(e.target.checked)} />
        Share with {s.parentFirstNames || 'parents'} (they get an alert)
      </label>
      {needsReason && <p className="text-xs text-warning-soft-foreground">Add a comment so parents know what to work on.</p>}
      <div className="flex gap-2">
        <Button size="sm" loading={save.isPending} disabled={needsReason} onClick={() => save.mutate()}>Save</Button>
        <Button size="sm" variant="ghost" onClick={onDone}>Cancel</Button>
      </div>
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
    mutationFn: (id: string) => api<{ message: string }>(`/centre/${slug}/teach/homework/${id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete', 'error'),
  })

  return (
    <div className="space-y-4">
      {adding
        ? <HomeworkForm slug={slug} seriesId={d.class.id} families={d.roster.length} onDone={() => setAdding(false)} />
        : <Button onClick={() => setAdding(true)}><Plus />Set homework</Button>}
      {d.homework.length === 0 && !adding && <Empty title="No homework yet" icon={NotebookPen} />}
      {d.homework.length > 0 && d.roster.length > 0 && <CompletionGrid d={d} slug={slug} />}
      {d.homework.map(h => editing === h.id
        ? <HomeworkForm key={h.id} slug={slug} seriesId={d.class.id} existing={h} onDone={() => setEditing(null)} />
        : <HomeworkCard key={h.id} h={h} slug={slug} onEdit={() => setEditing(h.id)}
            onDelete={async () => {
              if (await confirm({ title: `Delete "${h.title}"?`, description: 'Families will no longer see it, and its files are deleted.', confirmText: 'Delete', destructive: true }))
                remove.mutate(h.id)
            }}>
            {(h.completion?.length ?? 0) > 0 && (
              <p className="mt-3 text-xs text-muted-foreground">
                {h.completion!.filter(c => c.status !== 'Missing').length} of {d.roster.length} handed in
                {h.completion!.some(c => c.status === 'Missing') && ` · ${h.completion!.filter(c => c.status === 'Missing').length} missing`}
              </p>
            )}
          </HomeworkCard>)}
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
    mutationFn: (id: string) => api(`/centre/${slug}/teach/attachments/${id}/delete`, { method: 'POST', body: {} }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['t', slug] }),
  })

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true); setError(null)
    try {
      const body = { title: f.title, instructions: f.instructions || null, dueDate: f.dueDate || null }
      const id = existing
        ? (await api(`/centre/${slug}/teach/homework/${existing.id}`, { method: 'PUT', body }), existing.id)
        : (await api<string>(`/centre/${slug}/teach/classes/${seriesId}/homework`, { method: 'POST', body }))
      for (const file of files) await upload(`/centre/${slug}/teach/homework/${id}/attachments`, file)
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

/**
 * Students down the side, the latest homework across the top. Tap a cell to cycle:
 * not marked → handed in → late → not handed in → not marked. Each tap saves straight away.
 */
function CompletionGrid({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const cols = d.homework.slice(0, 6)
  const order: (HomeworkStatus | null)[] = [null, 'Done', 'Late', 'Missing']
  const [pending, setPending] = useState<Record<string, HomeworkStatus | null>>({})
  const status = (hwId: string, studentId: string) => {
    const key = `${hwId}:${studentId}`
    if (key in pending) return pending[key]
    return d.homework.find(h => h.id === hwId)?.completion?.find(c => c.studentId === studentId)?.status ?? null
  }
  async function cycle(hwId: string, studentId: string) {
    const next = order[(order.indexOf(status(hwId, studentId)) + 1) % order.length]
    setPending(p => ({ ...p, [`${hwId}:${studentId}`]: next }))
    try {
      await api(`/centre/${slug}/teach/homework/${hwId}/completion`, { method: 'POST', body: { marks: [{ studentId, status: next }] } })
      qc.invalidateQueries({ queryKey: ['t', slug] })
    } catch (e) {
      setPending(p => { const c = { ...p }; delete c[`${hwId}:${studentId}`]; return c })
      toast(e instanceof Error ? e.message : 'Could not save', 'error')
    }
  }
  return (
    <Card className="animate-rise overflow-hidden">
      <div className="flex flex-wrap items-center justify-between gap-2 px-5 pt-4">
        <h3 className="font-semibold">Who handed it in</h3>
        <p className="flex flex-wrap gap-2 text-xs text-muted-foreground">
          {(['Done', 'Late', 'Missing'] as HomeworkStatus[]).map(k => (
            <span key={k} className="inline-flex items-center gap-1"><span className={cn('grid size-5 place-items-center rounded font-bold', homeworkStatusMeta[k].cls)}>{homeworkStatusMeta[k].short}</span>{homeworkStatusMeta[k].label}</span>
          ))}
        </p>
      </div>
      <p className="px-5 text-xs text-muted-foreground">Tap a box to change it. Saved straight away.</p>
      <div className="overflow-x-auto px-5 pb-4 pt-3">
        <table className="min-w-max border-separate border-spacing-1 text-sm">
          <thead>
            <tr>
              <th className="sticky left-0 bg-card text-left font-medium text-muted-foreground">Student</th>
              {cols.map(h => <th key={h.id} className="max-w-28 truncate px-1 text-center text-xs font-medium text-muted-foreground" title={h.title}>{h.title}</th>)}
            </tr>
          </thead>
          <tbody>
            {d.roster.map(s => (
              <tr key={s.studentId}>
                <td className="sticky left-0 bg-card pr-3 font-medium">{s.firstName}</td>
                {cols.map(h => {
                  const st = status(h.id, s.studentId)
                  return (
                    <td key={h.id} className="text-center">
                      <button type="button" onClick={() => cycle(h.id, s.studentId)}
                        aria-label={`${s.firstName}, ${h.title}: ${st ? homeworkStatusMeta[st].label : 'not marked'}`}
                        className={cn('size-9 rounded-lg text-sm font-bold transition hover:ring-2 hover:ring-ring/30',
                          st ? homeworkStatusMeta[st].cls : 'border border-dashed text-muted-foreground')}>
                        {st ? homeworkStatusMeta[st].short : ''}
                      </button>
                    </td>
                  )
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  )
}

// ---------------- Curriculum ----------------

function CurriculumTab({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const [choice, setChoice] = useState('')
  const assign = useMutation({
    mutationFn: (curriculumId: string | null) => api<{ message: string }>(`/centre/${slug}/teach/classes/${d.class.id}/curriculum`, { method: 'POST', body: { curriculumId } }),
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
      <Card className="animate-rise px-5 py-2"><TopicList topics={cur.topics} currentWeek={d.class.currentWeek} slug={slug} /></Card>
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

// ---------------- Messages (announcements) ----------------

function Messages({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const confirm = useConfirm()
  const [body, setBody] = useState('')
  const hasFamilies = d.roster.some(r => r.parentFirstNames)
  const send = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/teach/classes/${d.class.id}/announcements`, { method: 'POST', body: { body } }),
    onSuccess: r => { toast(r.message); setBody(''); qc.invalidateQueries({ queryKey: ['t', slug] }) },
    onError: e => toast(e instanceof Error ? e.message : 'Could not send', 'error'),
  })
  const remove = useMutation({
    mutationFn: (id: string) => api<{ message: string }>(`/centre/${slug}/teach/announcements/${id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); qc.invalidateQueries({ queryKey: ['t', slug] }) },
  })
  const list = d.announcements ?? []
  return (
    <div className="space-y-4">
      <Card className="animate-rise space-y-3 p-5">
        <div>
          <h3 className="font-semibold">Message every family in {d.class.title}</h3>
          <p className="text-sm text-muted-foreground">Parents of all {d.roster.length} student{d.roster.length === 1 ? '' : 's'} get an alert. Good for reminders like "bring a calculator".</p>
        </div>
        <textarea className={textareaCls} rows={3} maxLength={2000} value={body} onChange={e => setBody(e.target.value)}
          placeholder="Reminder: test next week on fractions. Please bring a calculator." aria-label="Message" />
        <Button loading={send.isPending} disabled={!body.trim() || !hasFamilies} onClick={() => send.mutate()}><Send />Send to families</Button>
        {!hasFamilies && <p className="text-xs text-muted-foreground">No families are enrolled yet.</p>}
      </Card>
      {list.length === 0 ? <Empty title="No messages yet" icon={Megaphone} /> : list.map(a => (
        <Card key={a.id} className="animate-rise flex gap-3 p-4">
          <Avatar name={a.authorName} size={36} />
          <div className="min-w-0 flex-1">
            <p className="text-xs text-muted-foreground">{a.authorName} · {fmtDateTime(a.createdAt)}</p>
            <p className="mt-1 whitespace-pre-wrap text-sm leading-relaxed">{a.body}</p>
          </div>
          <Button size="sm" variant="ghost" className="hover:text-danger-soft-foreground" aria-label="Remove message"
            onClick={async () => { if (await confirm({ title: 'Remove this message?', description: 'It disappears from the class page. Alerts already sent stay in parents\' alert lists.', confirmText: 'Remove', destructive: true })) remove.mutate(a.id) }}>
            <Trash2 />
          </Button>
        </Card>
      ))}
    </div>
  )
}
