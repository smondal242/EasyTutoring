import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, UserPlus } from 'lucide-react'
import { api, type Teacher } from '../api'
import { base, tq, useSlug } from '../hooks'
import { Avatar, Button, Card, ErrorBox, Field, Loading, PageTitle, inputCls, textareaCls, useToast } from '../ui'

const days = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']
const iso = (d: Date) => d.toISOString().slice(0, 10)

function Section({ title, hint, children }: { title: string; hint?: string; children: React.ReactNode }) {
  return (
    <Card className="animate-rise p-5">
      <h2 className="font-semibold tracking-tight">{title}</h2>
      {hint && <p className="mb-4 mt-0.5 text-sm text-muted-foreground">{hint}</p>}
      <div className={hint ? '' : 'mt-4'}><div className="space-y-4">{children}</div></div>
    </Card>
  )
}

export default function NewClass() {
  const slug = useSlug()
  const nav = useNavigate()
  const qc = useQueryClient()
  const toast = useToast()
  const teachers = useQuery({ queryKey: tq(slug, 'teachers'), queryFn: () => api<Teacher[]>(`/c/${slug}/teachers`) })

  const nextMonday = new Date(); nextMonday.setDate(nextMonday.getDate() + ((8 - nextMonday.getDay()) % 7 || 7))
  const termEnd = new Date(nextMonday); termEnd.setDate(termEnd.getDate() + 7 * 10 - 1)

  const [f, setF] = useState({
    title: '', subject: '', description: '', teacherId: '', capacity: 8, price: 420, priceNote: 'per term (GST incl.)',
    dayOfWeek: 'Tuesday', startTime: '16:00', durationMinutes: 60, startDate: iso(nextMonday), endDate: iso(termEnd), room: '',
  })
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF(p => ({ ...p, [k]: v }))

  const create = useMutation({
    mutationFn: () => api(`/c/${slug}/classes`, {
      method: 'POST',
      body: { ...f, teacherId: f.teacherId || teachers.data?.[0]?.id, priceCents: Math.round(f.price * 100), room: f.room || null, description: f.description || null },
    }),
    onSuccess: () => {
      toast(`${f.title} created with its weekly sessions.`)
      qc.invalidateQueries({ queryKey: ['t', slug] })
      nav(`${base(slug)}/classes`)
    },
    onError: e => toast(e instanceof Error ? e.message : 'Could not create class', 'error'),
  })

  if (teachers.isLoading) return <Loading />
  if (teachers.error) return <ErrorBox error={teachers.error} />

  return (
    <div className="mx-auto max-w-2xl space-y-5">
      <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
      <PageTitle sub="Weekly sessions are generated between the start and end dates, in Sydney time.">Add a class</PageTitle>

      <AddTeacher slug={slug} />

      <form onSubmit={(e: FormEvent) => { e.preventDefault(); create.mutate() }} className="space-y-5">
        <Section title="The basics">
          <Field label="Class name"><input className={inputCls} required value={f.title} onChange={e => set('title', e.target.value)} placeholder="Year 6 Maths" /></Field>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Subject"><input className={inputCls} required value={f.subject} onChange={e => set('subject', e.target.value)} placeholder="Maths" /></Field>
            <Field label="Teacher">
              <select className={inputCls} required value={f.teacherId || teachers.data?.[0]?.id || ''} onChange={e => set('teacherId', e.target.value)}>
                {teachers.data?.length === 0 && <option value="">Add a teacher first</option>}
                {teachers.data?.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
              </select>
            </Field>
          </div>
          <Field label="Description (optional)"><textarea className={textareaCls} rows={3} value={f.description} onChange={e => set('description', e.target.value)} placeholder="What students will cover…" /></Field>
        </Section>

        <Section title="Schedule">
          <div className="grid gap-4 sm:grid-cols-3">
            <Field label="Day"><select className={inputCls} value={f.dayOfWeek} onChange={e => set('dayOfWeek', e.target.value)}>{days.map(d => <option key={d}>{d}</option>)}</select></Field>
            <Field label="Start time"><input className={inputCls} type="time" required value={f.startTime} onChange={e => set('startTime', e.target.value)} /></Field>
            <Field label="Length (min)"><input className={inputCls} type="number" min={15} max={480} step={5} value={f.durationMinutes} onChange={e => set('durationMinutes', +e.target.value)} /></Field>
            <Field label="First session on/after"><input className={inputCls} type="date" required value={f.startDate} onChange={e => set('startDate', e.target.value)} /></Field>
            <Field label="Last session on/before"><input className={inputCls} type="date" required value={f.endDate} onChange={e => set('endDate', e.target.value)} /></Field>
            <Field label="Room (optional)"><input className={inputCls} value={f.room} onChange={e => set('room', e.target.value)} /></Field>
          </div>
        </Section>

        <Section title="Capacity and fee">
          <div className="grid gap-4 sm:grid-cols-3">
            <Field label="Max students"><input className={inputCls} type="number" min={1} max={200} value={f.capacity} onChange={e => set('capacity', +e.target.value)} /></Field>
            <Field label="Fee (AUD)"><input className={inputCls} type="number" min={0} step="0.01" value={f.price} onChange={e => set('price', +e.target.value)} /></Field>
            <Field label="Fee is…"><input className={inputCls} value={f.priceNote} onChange={e => set('priceNote', e.target.value)} /></Field>
          </div>
        </Section>

        {create.error && <ErrorBox error={create.error} />}
        <div className="flex gap-3">
          <Button type="submit" size="lg" className="flex-1 sm:flex-none" loading={create.isPending} disabled={!teachers.data?.length}>Create class</Button>
          <Button type="button" size="lg" variant="outline" onClick={() => nav(-1)}>Cancel</Button>
        </div>
      </form>
    </div>
  )
}

function AddTeacher({ slug }: { slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const teachers = useQuery({ queryKey: tq(slug, 'teachers'), queryFn: () => api<Teacher[]>(`/c/${slug}/teachers`) })
  const [open, setOpen] = useState(false)
  const [name, setName] = useState('')
  const [bio, setBio] = useState('')
  const add = useMutation({
    mutationFn: () => api(`/c/${slug}/teachers`, { method: 'POST', body: { name, bio: bio || null, photoUrl: null } }),
    onSuccess: () => { toast(`${name} added as a teacher.`); setName(''); setBio(''); setOpen(false); qc.invalidateQueries({ queryKey: ['t', slug] }) },
    onError: e => toast(e instanceof Error ? e.message : 'Could not add teacher', 'error'),
  })
  return (
    <Card className="animate-rise p-5">
      <div className="flex items-center justify-between gap-3">
        <div className="flex -space-x-2">{teachers.data?.slice(0, 4).map(t => <Avatar key={t.id} name={t.name} size={32} className="ring-2 ring-card" />)}</div>
        <p className="flex-1 text-sm text-muted-foreground">{teachers.data?.length ?? 0} teacher{teachers.data?.length === 1 ? '' : 's'} at your centre</p>
        {!open && <Button variant="soft" size="sm" onClick={() => setOpen(true)}><UserPlus />Add teacher</Button>}
      </div>
      {open && (
        <div className="mt-4 space-y-4 border-t pt-4">
          <Field label="Teacher name"><input className={inputCls} value={name} onChange={e => setName(e.target.value)} /></Field>
          <Field label="Short profile"><textarea className={textareaCls} rows={2} value={bio} onChange={e => setBio(e.target.value)} placeholder="Qualifications, experience…" /></Field>
          <div className="flex gap-2">
            <Button disabled={!name.trim()} loading={add.isPending} onClick={() => add.mutate()}>Save teacher</Button>
            <Button variant="ghost" onClick={() => setOpen(false)}>Cancel</Button>
          </div>
        </div>
      )}
    </Card>
  )
}
