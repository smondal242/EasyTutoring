import { useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowDown, ArrowLeft, ArrowUp, BookOpen, FilePlus2, Plus, Trash2 } from 'lucide-react'
import { api, upload, type AttachmentInfo, type CurriculumDetail, type CurriculumSummary, type TeacherInfo } from '../../api'
import { AttachmentLink } from '../../teaching'
import { cn } from '../../lib/utils'
import { base, tq, useMe, useSlug } from '../../hooks'
import { Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, inputCls, textareaCls, useConfirm, useToast } from '../../ui'

export default function Curricula() {
  const slug = useSlug()
  const q = useQuery({ queryKey: tq(slug, 'teach', 'curricula'), queryFn: () => api<CurriculumSummary[]>(`/centre/${slug}/teach/curricula`) })
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  return (
    <div className="space-y-5">
      <PageTitle sub="Your topic plans. A class follows one curriculum; several classes can share one and each tracks its own progress."
        action={<Button asChild><Link to={`${base(slug)}/curricula/new`}><Plus />New curriculum</Link></Button>}>
        Curricula
      </PageTitle>
      {q.data!.length === 0 && <Empty title="No curricula yet" icon={BookOpen} hint="Create one, add your topics for the term, then choose it on a class." />}
      <div className="grid gap-4 md:grid-cols-2">
        {q.data!.map(c => (
          <Link key={c.id} to={`${base(slug)}/curricula/${c.id}`} className="group block rounded-2xl outline-none focus-visible:ring-4 focus-visible:ring-ring/30">
            <Card className="animate-rise h-full p-5 transition group-hover:shadow-pop">
              <div className="flex items-start justify-between gap-2">
                <h2 className="font-bold leading-tight tracking-tight">{c.title}</h2>
                {c.subject && <Badge tone="primary" className="shrink-0">{c.subject}</Badge>}
              </div>
              {c.description && <p className="mt-1 line-clamp-2 text-sm text-muted-foreground">{c.description}</p>}
              <p className="mt-3 text-xs text-muted-foreground">
                {c.topicCount} topic{c.topicCount === 1 ? '' : 's'} · by {c.teacherName}
                {c.usedBy.length > 0 ? ` · used by ${c.usedBy.join(', ')}` : ' · not used by a class yet'}
              </p>
            </Card>
          </Link>
        ))}
      </div>
    </div>
  )
}

type DraftTopic = { key: string; id: string | null; title: string; details: string; plannedWeek: string }
let seq = 0
const blank = (): DraftTopic => ({ key: `n${++seq}`, id: null, title: '', details: '', plannedWeek: '' })

export function CurriculumEditor() {
  const slug = useSlug()
  const { id } = useParams()
  const isNew = !id || id === 'new'
  const q = useQuery({ queryKey: tq(slug, 'teach', 'curriculum', id ?? 'new'), enabled: !isNew,
    queryFn: () => api<CurriculumDetail>(`/centre/${slug}/teach/curricula/${id}`) })
  if (!isNew && q.isLoading) return <Loading />
  if (!isNew && q.error) return <ErrorBox error={q.error} />
  return <Editor slug={slug} existing={isNew ? undefined : q.data} key={id ?? 'new'} />
}

function Editor({ slug, existing }: { slug: string; existing?: CurriculumDetail }) {
  const nav = useNavigate()
  const qc = useQueryClient()
  const toast = useToast()
  const confirm = useConfirm()
  const me = useMe()
  const [params] = useSearchParams()
  const assignTo = params.get('assignTo')
  const isOwner = me.data?.tenants.find(t => t.slug === slug)?.role === 'Owner'
  const teachers = useQuery({ queryKey: tq(slug, 'teachers'), enabled: isOwner, queryFn: () => api<TeacherInfo[]>(`/centre/${slug}/teachers`) })
  const readOnly = existing ? !existing.canEdit : false

  const [f, setF] = useState({ title: existing?.title ?? '', subject: existing?.subject ?? '', description: existing?.description ?? '', teacherId: existing?.teacherId ?? '' })
  const [topics, setTopics] = useState<DraftTopic[]>(() => existing?.topics.length
    ? existing.topics.map(t => ({ key: t.id, id: t.id, title: t.title, details: t.details ?? '', plannedWeek: t.plannedWeek?.toString() ?? '' }))
    : [blank(), blank(), blank()])
  const setTopic = (i: number, patch: Partial<DraftTopic>) => setTopics(ts => ts.map((t, j) => j === i ? { ...t, ...patch } : t))
  const move = (i: number, by: number) => setTopics(ts => {
    const j = i + by; if (j < 0 || j >= ts.length) return ts
    const c = [...ts]; [c[i], c[j]] = [c[j], c[i]]; return c
  })

  const save = useMutation({
    mutationFn: async () => {
      const body = {
        title: f.title, subject: f.subject, description: f.description || null, teacherId: isOwner && f.teacherId ? f.teacherId : null,
        topics: topics.filter(t => t.title.trim()).map(t => ({ id: t.id, title: t.title, details: t.details || null, plannedWeek: t.plannedWeek ? Number(t.plannedWeek) : null })),
      }
      if (existing) { await api(`/centre/${slug}/teach/curricula/${existing.id}`, { method: 'PUT', body }); return existing.id }
      const r = await api<{ id: string }>(`/centre/${slug}/teach/curricula`, { method: 'POST', body })
      if (assignTo) await api(`/centre/${slug}/teach/classes/${assignTo}/curriculum`, { method: 'POST', body: { curriculumId: r.id } })
      return r.id
    },
    onSuccess: () => {
      toast(existing ? `${f.title} saved.` : assignTo ? `${f.title} created and set for the class.` : `${f.title} created.`)
      qc.invalidateQueries({ queryKey: ['t', slug] })
      nav(assignTo ? `${base(slug)}/teach/${assignTo}?tab=curriculum` : `${base(slug)}/curricula`)
    },
    onError: e => toast(e instanceof Error ? e.message : 'Could not save', 'error'),
  })
  const remove = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/teach/curricula/${existing!.id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); qc.invalidateQueries({ queryKey: ['t', slug] }); nav(`${base(slug)}/curricula`) },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete', 'error'),
  })

  const removedWithProgress = existing ? existing.topics.filter(t => !topics.some(d => d.id === t.id)).length : 0

  return (
    <div className="mx-auto max-w-2xl space-y-5">
      <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
      <PageTitle sub={existing ? `By ${existing.teacherName}${existing.usedBy.length ? ` · used by ${existing.usedBy.join(', ')}` : ''}` : 'List the topics you plan to teach, in order. Planned weeks let the class show "on track" or "behind".'}>
        {existing ? existing.title : 'New curriculum'}
      </PageTitle>
      {readOnly && <ErrorBox error={new Error('Only the teacher who owns this curriculum can change it.')} />}

      <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate() }} className="space-y-5">
        <fieldset disabled={readOnly} className="space-y-5">
          <Card className="animate-rise space-y-4 p-5">
            <Field label="Name"><input className={inputCls} required maxLength={200} value={f.title} onChange={e => setF({ ...f, title: e.target.value })} placeholder="Year 5 Maths: Term 1" /></Field>
            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="Subject"><input className={inputCls} value={f.subject} onChange={e => setF({ ...f, subject: e.target.value })} placeholder="Maths" /></Field>
              {isOwner && (
                <Field label="Owned by">
                  <select className={inputCls} value={f.teacherId} onChange={e => setF({ ...f, teacherId: e.target.value })}>
                    <option value="">{existing ? existing.teacherName : 'Choose a teacher'}</option>
                    {teachers.data?.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
                  </select>
                </Field>
              )}
            </div>
            <Field label="Description (optional)"><textarea className={textareaCls} rows={2} value={f.description} onChange={e => setF({ ...f, description: e.target.value })} /></Field>
          </Card>

          <Card className="animate-rise p-5">
            <h2 className="mb-3 font-semibold">Topics</h2>
            <ol className="space-y-3">
              {topics.map((t, i) => (
                <li key={t.key} className="rounded-xl border p-3">
                  <div className="flex items-start gap-2">
                    <span className="tabular mt-2.5 w-6 shrink-0 text-right text-sm font-bold text-muted-foreground">{i + 1}</span>
                    <div className="min-w-0 flex-1 space-y-2">
                      <div className="flex gap-2">
                        <input className={cn(inputCls, 'min-w-0 flex-1')} value={t.title} maxLength={200} onChange={e => setTopic(i, { title: e.target.value })} placeholder="Topic title" aria-label={`Topic ${i + 1} title`} />
                        <input className={cn(inputCls, 'w-24 shrink-0')} type="number" min={1} max={60} value={t.plannedWeek} onChange={e => setTopic(i, { plannedWeek: e.target.value })} placeholder="Week" aria-label={`Topic ${i + 1} planned week`} />
                      </div>
                      <input className={inputCls} value={t.details} maxLength={4000} onChange={e => setTopic(i, { details: e.target.value })} placeholder="Details (optional)" aria-label={`Topic ${i + 1} details`} />
                      {t.id && existing && !readOnly
                        ? <TopicFiles slug={slug} topicId={t.id} files={existing.topics.find(x => x.id === t.id)?.resources ?? []} />
                        : existing && !t.id && <p className="text-xs text-muted-foreground">Save to attach worksheets to this topic.</p>}
                    </div>
                    <div className="flex shrink-0 flex-col">
                      <Button type="button" size="icon" variant="ghost" className="size-8" onClick={() => move(i, -1)} disabled={i === 0} aria-label="Move up"><ArrowUp /></Button>
                      <Button type="button" size="icon" variant="ghost" className="size-8" onClick={() => move(i, 1)} disabled={i === topics.length - 1} aria-label="Move down"><ArrowDown /></Button>
                      <Button type="button" size="icon" variant="ghost" className="size-8 hover:text-danger-soft-foreground" onClick={() => setTopics(ts => ts.filter((_, j) => j !== i))} aria-label="Remove topic"><Trash2 /></Button>
                    </div>
                  </div>
                </li>
              ))}
            </ol>
            <Button type="button" variant="soft" className="mt-3" onClick={() => setTopics(ts => [...ts, blank()])}><Plus />Add topic</Button>
            {removedWithProgress > 0 && <p className="mt-3 text-sm text-warning-soft-foreground">{removedWithProgress} removed topic{removedWithProgress === 1 ? '' : 's'} will lose any progress recorded for them.</p>}
          </Card>
        </fieldset>

        {!readOnly && (
          <div className="flex flex-wrap gap-2">
            <Button type="submit" size="lg" loading={save.isPending}>{existing ? 'Save curriculum' : assignTo ? 'Create and use for class' : 'Create curriculum'}</Button>
            <Button type="button" size="lg" variant="outline" onClick={() => nav(-1)}>Cancel</Button>
            {existing && (
              <Button type="button" size="lg" variant="destructive" className="sm:ml-auto" loading={remove.isPending}
                onClick={async () => { if (await confirm({ title: `Delete ${existing.title}?`, description: 'Its topics and recorded progress are deleted. Classes must use another curriculum first.', confirmText: 'Delete', destructive: true })) remove.mutate() }}>
                <Trash2 />Delete
              </Button>
            )}
          </div>
        )}
      </form>
    </div>
  )
}

/** Reusable PDFs on a topic (worksheets, notes). Every class following this curriculum, and its parents, can open them. */
function TopicFiles({ slug, topicId, files }: { slug: string; topicId: string; files: AttachmentInfo[] }) {
  const qc = useQueryClient()
  const toast = useToast()
  const input = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState(false)
  const refresh = () => qc.invalidateQueries({ queryKey: ['t', slug] })
  async function add(list: FileList | null) {
    if (!list?.length) return
    const chosen = Array.from(list)
    setBusy(true)
    try {
      for (const f of chosen) await upload(`/centre/${slug}/teach/topics/${topicId}/resources`, f)
      toast(chosen.length === 1 ? `${chosen[0].name} added.` : `${chosen.length} files added.`)
    } catch (e) { toast(e instanceof Error ? e.message : 'Upload failed', 'error') }
    finally { setBusy(false); refresh(); if (input.current) input.current.value = '' }
  }
  async function remove(id: string) {
    try { await api(`/centre/${slug}/teach/attachments/${id}/delete`, { method: 'POST', body: {} }); refresh() }
    catch (e) { toast(e instanceof Error ? e.message : 'Could not remove', 'error') }
  }
  return (
    <div className="flex flex-wrap items-center gap-2">
      {files.map(f => <AttachmentLink key={f.id} slug={slug} a={f} onRemove={() => remove(f.id)} />)}
      <input ref={input} type="file" accept="application/pdf,.pdf" multiple className="sr-only" onChange={e => add(e.target.files)} />
      <Button type="button" size="sm" variant="ghost" loading={busy} onClick={() => input.current?.click()}><FilePlus2 />Add PDF</Button>
    </div>
  )
}
