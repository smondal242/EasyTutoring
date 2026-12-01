import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Eye, EyeOff, Pencil, Plus, Trash2, Trophy } from 'lucide-react'
import { api, fmtDate, num, type Assessment, type TeachClassDetail } from '../../api'
import { tq } from '../../hooks'
import { Badge, Button, Card, Empty, ErrorBox, Field, Loading, inputCls, useConfirm, useToast } from '../../ui'
import { cn } from '../../lib/utils'

const today = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Australia/Sydney' }).format(new Date())

/** Tests and scores for one class. Scores stay private until the teacher releases a test to families. */
export function ScoresTab({ d, slug }: { d: TeachClassDetail; slug: string }) {
  const seriesId = d.class.id
  const q = useQuery({ queryKey: tq(slug, 'teach', 'assessments', seriesId), queryFn: () => api<Assessment[]>(`/centre/${slug}/teach/classes/${seriesId}/assessments`) })
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<string | null>(null)

  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const list = q.data!
  return (
    <div className="space-y-4">
      {adding
        ? <AssessmentForm slug={slug} seriesId={seriesId} onDone={() => setAdding(false)} />
        : <Button onClick={() => setAdding(true)}><Plus />Add a test</Button>}
      {list.length === 0 && !adding && <Empty title="No tests yet" hint="Add a test or quiz, then enter each student's score." icon={Trophy} />}
      {list.map(a => editing === a.id
        ? <AssessmentForm key={a.id} slug={slug} seriesId={seriesId} existing={a} onDone={() => setEditing(null)} />
        : <AssessmentCard key={a.id} a={a} d={d} slug={slug} onEdit={() => setEditing(a.id)} />)}
    </div>
  )
}

function useRefresh(slug: string) {
  const qc = useQueryClient()
  return () => qc.invalidateQueries({ queryKey: ['t', slug] })
}

function AssessmentForm({ slug, seriesId, existing, onDone }: { slug: string; seriesId: string; existing?: Assessment; onDone: () => void }) {
  const toast = useToast()
  const refresh = useRefresh(slug)
  const [f, setF] = useState({ title: existing?.title ?? '', date: existing?.date ?? today(), maxScore: existing ? num(existing.maxScore) : '', share: existing?.shared ?? false })
  const save = useMutation({
    mutationFn: () => {
      const body = { title: f.title, date: f.date, maxScore: Number(f.maxScore), shareWithParents: f.share }
      return existing
        ? api<{ message: string }>(`/centre/${slug}/teach/assessments/${existing.id}`, { method: 'PUT', body })
        : api<{ message: string }>(`/centre/${slug}/teach/classes/${seriesId}/assessments`, { method: 'POST', body })
    },
    onSuccess: r => { toast(r.message); refresh(); onDone() },
  })
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }
  return (
    <Card className="animate-rise p-5">
      <form onSubmit={submit} className="space-y-4">
        <h3 className="font-semibold">{existing ? 'Edit test' : 'Add a test'}</h3>
        <Field label="Title"><input className={inputCls} required maxLength={120} value={f.title} onChange={e => setF({ ...f, title: e.target.value })} placeholder="Fractions quiz" /></Field>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Date"><input className={inputCls} type="date" required value={f.date} onChange={e => setF({ ...f, date: e.target.value })} /></Field>
          <Field label="Out of"><input className={inputCls} type="number" inputMode="decimal" required min={0.01} max={1000} step="any" value={f.maxScore} onChange={e => setF({ ...f, maxScore: e.target.value })} placeholder="20" /></Field>
        </div>
        <label className="flex items-start gap-2 text-sm">
          <input type="checkbox" className="mt-0.5 size-4 accent-[var(--primary)]" checked={f.share} onChange={e => setF({ ...f, share: e.target.checked })} />
          <span>Families can see their child's result<span className="block text-xs text-muted-foreground">Tick this once the marks are in. Parents see only their own child's score, and get an alert.</span></span>
        </label>
        {save.error && <ErrorBox error={save.error} />}
        <div className="flex gap-2">
          <Button type="submit" loading={save.isPending}>{existing ? 'Save' : 'Add test'}</Button>
          <Button type="button" variant="ghost" onClick={onDone}>Cancel</Button>
        </div>
      </form>
    </Card>
  )
}

/** One test with a score box per student. Scores are saved together with the button, so a half-typed mark is never sent. */
function AssessmentCard({ a, d, slug, onEdit }: { a: Assessment; d: TeachClassDetail; slug: string; onEdit: () => void }) {
  const toast = useToast()
  const confirm = useConfirm()
  const refresh = useRefresh(slug)
  const saved = new Map(a.scores.map(s => [s.studentId, num(s.score)]))
  const [draft, setDraft] = useState<Record<string, string>>({})
  const value = (id: string) => draft[id] ?? saved.get(id) ?? ''
  const changed = d.roster.filter(s => value(s.studentId) !== (saved.get(s.studentId) ?? ''))
  const invalid = (id: string) => { const v = value(id); return v !== '' && (isNaN(Number(v)) || Number(v) < 0 || Number(v) > a.maxScore) }

  const save = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/teach/assessments/${a.id}/scores`, {
      method: 'POST', body: { scores: changed.map(s => ({ studentId: s.studentId, score: value(s.studentId) === '' ? null : Number(value(s.studentId)) })) },
    }),
    onSuccess: r => { toast(r.message); setDraft({}); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not save', 'error'),
  })
  const toggleShare = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/teach/assessments/${a.id}`, {
      method: 'PUT', body: { title: a.title, date: a.date, maxScore: a.maxScore, shareWithParents: !a.shared },
    }),
    onSuccess: r => { toast(r.message); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not change sharing', 'error'),
  })
  const remove = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/teach/assessments/${a.id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); refresh() },
  })

  return (
    <Card className="animate-rise p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h3 className="text-lg font-bold tracking-tight">{a.title}</h3>
          <p className="text-sm text-muted-foreground">
            {fmtDate(a.date)} · out of {num(a.maxScore)}
            {a.averagePercent !== null && ` · class average ${num(a.averagePercent)}%`}
          </p>
        </div>
        <div className="flex items-center gap-1">
          <Badge tone={a.shared ? 'success' : 'neutral'}>{a.shared ? 'Families can see it' : 'Private'}</Badge>
          <Button size="sm" variant="ghost" aria-label="Edit test" onClick={onEdit}><Pencil /></Button>
          <Button size="sm" variant="ghost" className="hover:text-danger-soft-foreground" aria-label="Delete test"
            onClick={async () => { if (await confirm({ title: `Delete "${a.title}"?`, description: 'All its scores are deleted too. This cannot be undone.', confirmText: 'Delete', destructive: true })) remove.mutate() }}>
            <Trash2 />
          </Button>
        </div>
      </div>

      {d.roster.length === 0 ? <p className="mt-4 text-sm text-muted-foreground">No students are enrolled yet.</p> : (
        <ul className="mt-4 divide-y">
          {d.roster.map(s => {
            const bad = invalid(s.studentId)
            const pct = value(s.studentId) !== '' && !bad ? (Number(value(s.studentId)) / a.maxScore) * 100 : null
            return (
              <li key={s.studentId} className="flex items-center gap-3 py-2">
                <label htmlFor={`${a.id}-${s.studentId}`} className="min-w-0 flex-1 truncate text-sm font-medium">{s.firstName}</label>
                {pct !== null && <span className="tabular text-xs text-muted-foreground">{num(Math.round(pct * 10) / 10)}%</span>}
                <input id={`${a.id}-${s.studentId}`} type="number" inputMode="decimal" min={0} max={a.maxScore} step="any" placeholder="–"
                  aria-invalid={bad} value={value(s.studentId)} onChange={e => setDraft({ ...draft, [s.studentId]: e.target.value })}
                  className={cn(inputCls, 'tabular w-24 text-right', bad && 'border-danger')} />
                <span className="w-10 text-xs text-muted-foreground">/ {num(a.maxScore)}</span>
              </li>
            )
          })}
        </ul>
      )}

      <div className="mt-4 flex flex-wrap items-center gap-2">
        <Button size="sm" loading={save.isPending} disabled={changed.length === 0 || changed.some(s => invalid(s.studentId))} onClick={() => save.mutate()}>
          Save scores{changed.length > 0 && ` (${changed.length})`}
        </Button>
        {changed.length > 0 && <Button size="sm" variant="ghost" onClick={() => setDraft({})}>Undo changes</Button>}
        <Button size="sm" variant="outline" className="ml-auto" loading={toggleShare.isPending} disabled={changed.length > 0} onClick={() => toggleShare.mutate()}
          title={changed.length > 0 ? 'Save the scores first' : undefined}>
          {a.shared ? <><EyeOff />Hide from families</> : <><Eye />Release to families</>}
        </Button>
      </div>
    </Card>
  )
}
