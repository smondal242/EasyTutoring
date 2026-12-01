import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Archive, ArchiveRestore, ArrowLeft, BookOpen, Check, Pencil, Plus, Trash2, X } from 'lucide-react'
import { api, type Subject } from '../api'
import { base, tq, useSlug } from '../hooks'
import { Badge, Button, Card, Empty, ErrorBox, Loading, PageTitle, inputCls, useConfirm, useToast } from '../ui'
import { cn } from '../lib/utils'

export const useSubjects = (slug: string) =>
  useQuery({ queryKey: tq(slug, 'subjects'), queryFn: () => api<Subject[]>(`/centre/${slug}/subjects`) })

function useRefresh(slug: string) {
  const qc = useQueryClient()
  return () => qc.invalidateQueries({ queryKey: ['t', slug] })
}

/** Owner only: the subjects the centre teaches. A class picks one from this list, so "Maths" is never also "Mathematics". */
export default function Subjects() {
  const slug = useSlug()
  const q = useSubjects(slug)
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const subjects = q.data!
  const live = subjects.filter(s => !s.archived)
  const archived = subjects.filter(s => s.archived)

  return (
    <div className="space-y-5">
      <Button asChild variant="ghost" size="sm" className="-ml-2"><Link to={`${base(slug)}/classes`}><ArrowLeft />Classes</Link></Button>
      <PageTitle sub="The subjects you teach. When you set up a class you pick one of these, so every class and filter spells a subject the same way. Renaming a subject updates every class that uses it.">
        Subjects
      </PageTitle>

      <Card className="animate-rise p-5"><AddSubject slug={slug} /></Card>

      {subjects.length === 0 && <Empty title="No subjects yet" hint="Add the first subject you teach." icon={BookOpen} />}
      {live.length > 0 && (
        <Card className="animate-rise p-5">
          <ul className="divide-y">{live.map(s => <SubjectRow key={s.id} s={s} slug={slug} />)}</ul>
        </Card>
      )}
      {archived.length > 0 && (
        <Card className="animate-rise p-5">
          <h2 className="font-semibold tracking-tight">Archived</h2>
          <p className="mb-2 mt-0.5 text-sm text-muted-foreground">Classes that already teach these keep them. They cannot be chosen for new classes.</p>
          <ul className="divide-y">{archived.map(s => <SubjectRow key={s.id} s={s} slug={slug} />)}</ul>
        </Card>
      )}
    </div>
  )
}

function AddSubject({ slug }: { slug: string }) {
  const toast = useToast()
  const refresh = useRefresh(slug)
  const [name, setName] = useState('')
  const add = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/subjects`, { method: 'POST', body: { name, archived: false } }),
    onSuccess: r => { toast(r?.message ?? 'Subject added.'); setName(''); refresh() },
  })
  return (
    <form onSubmit={(e: FormEvent) => { e.preventDefault(); if (name.trim()) add.mutate() }} className="space-y-3">
      <div className="flex flex-col gap-2 sm:flex-row">
        <input className={inputCls} maxLength={60} value={name} onChange={e => setName(e.target.value)} placeholder="Add a subject, e.g. Chemistry" aria-label="New subject name" />
        <Button type="submit" loading={add.isPending} disabled={!name.trim()} className="sm:shrink-0"><Plus />Add subject</Button>
      </div>
      {add.error && <ErrorBox error={add.error} />}
    </form>
  )
}

function SubjectRow({ s, slug }: { s: Subject; slug: string }) {
  const toast = useToast()
  const confirm = useConfirm()
  const refresh = useRefresh(slug)
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState(s.name)

  const save = useMutation({
    mutationFn: (body: { name: string; archived: boolean }) => api<{ message: string }>(`/centre/${slug}/subjects/${s.id}`, { method: 'PUT', body }),
    onSuccess: (r, body) => {
      toast(body.archived !== s.archived ? (body.archived ? 'Subject archived. Existing classes keep it.' : 'Subject restored.') : (r?.message ?? 'Saved.'))
      setEditing(false); refresh()
    },
    onError: e => toast(e instanceof Error ? e.message : 'Could not change the subject', 'error'),
  })
  const remove = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/subjects/${s.id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete the subject', 'error'),
  })

  if (editing) {
    return (
      <li className="py-3">
        <form onSubmit={(e: FormEvent) => { e.preventDefault(); if (name.trim()) save.mutate({ name, archived: s.archived }) }} className="flex flex-col gap-2 sm:flex-row">
          <input className={inputCls} autoFocus maxLength={60} value={name} onChange={e => setName(e.target.value)} aria-label={`Rename ${s.name}`} />
          <div className="flex gap-2">
            <Button type="submit" size="sm" loading={save.isPending} disabled={!name.trim()}><Check />Save</Button>
            <Button type="button" size="sm" variant="ghost" onClick={() => { setName(s.name); setEditing(false) }}><X />Cancel</Button>
          </div>
        </form>
        {save.error && <div className="mt-2"><ErrorBox error={save.error} /></div>}
      </li>
    )
  }
  return (
    <li className="flex flex-wrap items-center gap-x-3 gap-y-1 py-3">
      <span className={cn('grid size-9 shrink-0 place-items-center rounded-full bg-primary-soft text-primary-soft-foreground', s.archived && 'bg-muted text-muted-foreground')}><BookOpen className="size-4" /></span>
      <div className="min-w-0 flex-1">
        <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">{s.name}{s.archived && <Badge>Archived</Badge>}</p>
        <p className="text-xs text-muted-foreground">{s.usedBy.length ? `Taught in ${s.usedBy.join(', ')}` : 'Not used by any class'}</p>
      </div>
      <div className="flex items-center">
        <Button size="sm" variant="ghost" aria-label={`Rename ${s.name}`} onClick={() => setEditing(true)}><Pencil /></Button>
        <Button size="sm" variant="ghost" loading={save.isPending} aria-label={s.archived ? `Restore ${s.name}` : `Archive ${s.name}`}
          onClick={() => save.mutate({ name: s.name, archived: !s.archived })}>{s.archived ? <ArchiveRestore /> : <Archive />}</Button>
        <Button size="sm" variant="ghost" className="hover:text-danger-soft-foreground" aria-label={`Delete ${s.name}`} loading={remove.isPending}
          onClick={async () => {
            if (await confirm({
              title: `Delete ${s.name}?`,
              description: s.usedBy.length ? 'Classes are teaching it, so it cannot be deleted. Archive it instead to stop new classes using it.' : 'This cannot be undone.',
              confirmText: 'Delete subject', destructive: true,
            })) remove.mutate()
          }}><Trash2 /></Button>
      </div>
    </li>
  )
}
