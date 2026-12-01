import { useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Bell, Plus, Trash2, UserPlus } from 'lucide-react'
import { api, type ClassItem, type Subject, type Teacher, type Venue } from '../api'
import { YEARS, yearLabel } from '../lib/years'
import { base, tq, useSlug } from '../hooks'
import { Avatar, Button, Card, ErrorBox, Field, Loading, PageTitle, inputCls, textareaCls, useConfirm, useToast } from '../ui'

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

type FormState = {
  title: string; subjectId: string; yearLevel: string; description: string; teacherId: string; capacity: number; price: number; priceNote: string
  dayOfWeek: string; startTime: string; durationMinutes: number; startDate: string; endDate: string; roomId: string
}

const fromClass = (c: ClassItem): FormState => ({
  title: c.title, subjectId: c.subjectId, yearLevel: c.yearLevel === null ? '' : String(c.yearLevel), description: c.description ?? '', teacherId: c.teacherId, capacity: c.capacity,
  price: c.priceCents / 100, priceNote: c.priceNote, dayOfWeek: c.dayOfWeek, startTime: c.startTime,
  durationMinutes: c.durationMinutes, startDate: c.startDate, endDate: c.endDate, roomId: c.roomId ?? '',
})

/** Add a class (/classes/new) or edit one (/classes/:id/edit). Owners only; the API enforces it too. */
export default function NewClass() {
  const slug = useSlug()
  const { id } = useParams()
  const classes = useQuery({
    queryKey: tq(slug, 'classes'), enabled: !!id,
    queryFn: () => api<ClassItem[]>(`/centre/${slug}/classes`),
  })
  if (!id) return <ClassForm slug={slug} />
  if (classes.isLoading) return <Loading />
  if (classes.error) return <ErrorBox error={classes.error} />
  const existing = classes.data?.find(c => c.id === id)
  if (!existing) return <ErrorBox error={new Error('This class no longer exists. It may have been deleted.')} />
  return <ClassForm slug={slug} existing={existing} key={existing.id} />
}

function ClassForm({ slug, existing }: { slug: string; existing?: ClassItem }) {
  const nav = useNavigate()
  const qc = useQueryClient()
  const toast = useToast()
  const confirm = useConfirm()
  const teachers = useQuery({ queryKey: tq(slug, 'teachers'), queryFn: () => api<Teacher[]>(`/centre/${slug}/teachers`) })
  const venues = useQuery({ queryKey: tq(slug, 'venues'), queryFn: () => api<Venue[]>(`/centre/${slug}/venues`) })
  const subjects = useQuery({ queryKey: tq(slug, 'subjects'), queryFn: () => api<Subject[]>(`/centre/${slug}/subjects`) })

  const nextMonday = new Date(); nextMonday.setDate(nextMonday.getDate() + ((8 - nextMonday.getDay()) % 7 || 7))
  const termEnd = new Date(nextMonday); termEnd.setDate(termEnd.getDate() + 7 * 10 - 1)

  const [f, setF] = useState<FormState>(() => existing ? fromClass(existing) : {
    title: '', subjectId: '', yearLevel: '', description: '', teacherId: '', capacity: 8, price: 420, priceNote: 'per term (GST incl.)',
    dayOfWeek: 'Tuesday', startTime: '16:00', durationMinutes: 60, startDate: iso(nextMonday), endDate: iso(termEnd), roomId: '',
  })
  const [note, setNote] = useState('')
  const set = <K extends keyof FormState>(k: K, v: FormState[K]) => setF(p => ({ ...p, [k]: v }))
  // A new class suggests its name ("Year 6 Maths") from the year and subject until the owner types their own.
  const [titleEdited, setTitleEdited] = useState(!!existing)
  const nameOf = (id: string) => subjects.data?.find(x => x.id === id)?.name
  const suggest = (p: FormState, year: string, subjectName?: string): FormState =>
    titleEdited || year === '' || !subjectName ? p : { ...p, title: `${yearLabel(Number(year))} ${subjectName}` }
  const pickYear = (v: string) => setF(p => suggest({ ...p, yearLevel: v }, v, nameOf(p.subjectId)))
  /** `name` is passed for a subject that was only just added, before the list has refreshed to include it. */
  const pickSubject = (v: string, name?: string) => setF(p => suggest({ ...p, subjectId: v }, p.yearLevel, name ?? nameOf(v)))
  const families = existing ? existing.enrolled + existing.waitlistCount : 0
  const done = () => { qc.invalidateQueries({ queryKey: ['t', slug] }); nav(`${base(slug)}/classes`) }

  const body = () => ({
    ...f, yearLevel: f.yearLevel === '' ? null : Number(f.yearLevel), teacherId: f.teacherId || teachers.data?.[0]?.id, priceCents: Math.round(f.price * 100),
    roomId: f.roomId || null, description: f.description || null,
  })
  const save = useMutation({
    mutationFn: () => existing
      ? api<{ message?: string }>(`/centre/${slug}/classes/${existing.id}`, { method: 'PUT', body: { ...body(), note: note || null } })
      : api<{ message?: string }>(`/centre/${slug}/classes`, { method: 'POST', body: body() }),
    onSuccess: r => { toast(existing ? (r?.message ?? `${f.title} saved.`) : `${f.title} created with its weekly sessions.`); done() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not save the class', 'error'),
  })
  const remove = useMutation({
    mutationFn: () => api<{ message?: string }>(`/centre/${slug}/classes/${existing!.id}/delete`, { method: 'POST', body: { note: note || null } }),
    onSuccess: r => {
      // Drop it from the cached list now so the card does not flash back while the list refetches.
      qc.setQueryData<ClassItem[]>(tq(slug, 'classes'), old => old?.filter(c => c.id !== existing!.id))
      toast(r?.message ?? 'Class deleted.'); done()
    },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete the class', 'error'),
  })
  const onDelete = async () => {
    if (!existing) return
    const ok = await confirm({
      title: `Delete ${existing.title}?`,
      description: families > 0
        ? `${existing.enrolled} enrolled and ${existing.waitlistCount} waiting will lose their place and get an alert${note ? ' with your message' : ''}. This cannot be undone.`
        : 'Nobody is booked into this class. This cannot be undone.',
      confirmText: 'Delete class', destructive: true,
    })
    if (ok) remove.mutate()
  }

  if (teachers.isLoading) return <Loading />
  if (teachers.error) return <ErrorBox error={teachers.error} />

  return (
    <div className="mx-auto max-w-2xl space-y-5">
      <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
      <PageTitle sub={existing
        ? 'Changes to the time, dates, teacher, room or fee are sent to every family with a place or a waitlist spot.'
        : 'Weekly sessions are generated between the start and end dates, in Sydney time.'}>
        {existing ? `Edit ${existing.title}` : 'Add a class'}
      </PageTitle>

      <AddTeacher slug={slug} />

      <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate() }} className="space-y-5">
        <Section title="The basics">
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Year level" hint={existing && existing.yearLevel === null ? 'This class has no year yet. Choose the one it teaches.' : 'Each class teaches one year.'}>
              <select className={inputCls} required value={f.yearLevel} onChange={e => pickYear(e.target.value)}>
                <option value="">Choose a year…</option>
                {YEARS.map(y => <option key={y} value={y}>{yearLabel(y)}</option>)}
              </select>
            </Field>
            <SubjectPicker slug={slug} subjects={subjects.data ?? []} loading={subjects.isLoading} value={f.subjectId} onChange={pickSubject} />
          </div>
          <Field label="Class name"><input className={inputCls} required value={f.title} onChange={e => { setTitleEdited(true); set('title', e.target.value) }} placeholder="Year 6 Maths" /></Field>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Teacher">
              <select className={inputCls} required value={f.teacherId || teachers.data?.[0]?.id || ''} onChange={e => set('teacherId', e.target.value)}>
                {teachers.data?.length === 0 && <option value="">Add a teacher first</option>}
                {teachers.data?.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
              </select>
            </Field>
          </div>
          <Field label="Description (optional)"><textarea className={textareaCls} rows={3} value={f.description} onChange={e => set('description', e.target.value)} placeholder="What students will cover…" /></Field>
        </Section>

        <Section title="Schedule" hint={existing ? 'Past sessions are kept. Upcoming sessions move to the new day and time.' : undefined}>
          <div className="grid gap-4 sm:grid-cols-3">
            <Field label="Day"><select className={inputCls} value={f.dayOfWeek} onChange={e => set('dayOfWeek', e.target.value)}>{days.map(d => <option key={d}>{d}</option>)}</select></Field>
            <Field label="Start time"><input className={inputCls} type="time" required value={f.startTime} onChange={e => set('startTime', e.target.value)} /></Field>
            <Field label="Length (min)"><input className={inputCls} type="number" min={15} max={480} step={5} value={f.durationMinutes} onChange={e => set('durationMinutes', +e.target.value)} /></Field>
            <Field label="First session on/after"><input className={inputCls} type="date" required value={f.startDate} onChange={e => set('startDate', e.target.value)} /></Field>
            <Field label="Last session on/before"><input className={inputCls} type="date" required value={f.endDate} onChange={e => set('endDate', e.target.value)} /></Field>
          </div>
          <RoomPicker venues={venues.data ?? []} loading={venues.isLoading} value={f.roomId} capacity={f.capacity} slug={slug} onChange={v => set('roomId', v)} />
        </Section>

        <Section title="Capacity and fee">
          <div className="grid gap-4 sm:grid-cols-3">
            <Field label="Max students" hint={existing && existing.enrolled > 0 ? `At least ${existing.enrolled} (enrolled now)` : undefined}>
              <input className={inputCls} type="number" min={Math.max(1, existing?.enrolled ?? 0)} max={200} value={f.capacity} onChange={e => set('capacity', +e.target.value)} />
            </Field>
            <Field label="Fee (AUD)"><input className={inputCls} type="number" min={0} step="0.01" value={f.price} onChange={e => set('price', +e.target.value)} /></Field>
            <Field label="Fee is…"><input className={inputCls} value={f.priceNote} onChange={e => set('priceNote', e.target.value)} /></Field>
          </div>
        </Section>

        {existing && (
          <Section title="Message to families (optional)"
            hint={families > 0
              ? `${families} famil${families === 1 ? 'y' : 'ies'} with a place or waitlist spot will get an alert about this change.`
              : 'Nobody is booked yet, so no alerts will be sent.'}>
            <Field label="Your message" hint="Added to the alert. Also used if you delete the class.">
              <textarea className={textareaCls} rows={3} maxLength={1000} value={note} onChange={e => setNote(e.target.value)}
                placeholder="e.g. Sorry for the change, Room 2 is being renovated this term." />
            </Field>
          </Section>
        )}

        {save.error && <ErrorBox error={save.error} />}
        <div className="flex gap-3">
          <Button type="submit" size="lg" className="flex-1 sm:flex-none" loading={save.isPending} disabled={!teachers.data?.length || remove.isPending}>
            {existing ? <><Bell />Save changes</> : 'Create class'}
          </Button>
          <Button type="button" size="lg" variant="outline" onClick={() => nav(-1)}>Cancel</Button>
        </div>
      </form>

      {existing && (
        <Card className="animate-rise border-danger-soft-foreground/30 p-5">
          <h2 className="font-semibold tracking-tight">Delete this class</h2>
          <p className="mt-0.5 text-sm text-muted-foreground">
            Cancels every place, offer and waitlist spot and all upcoming sessions. Families get an alert{note ? ' with your message above' : ''}.
          </p>
          <Button variant="destructive" className="mt-4" loading={remove.isPending} disabled={save.isPending} onClick={onDelete}><Trash2 />Delete class</Button>
        </Card>
      )}
    </div>
  )
}

/** Choose the subject from the centre's list (archived ones only if the class already uses it), or add a new one without leaving the form. */
function SubjectPicker({ slug, subjects, loading, value, onChange }: {
  slug: string; subjects: Subject[]; loading: boolean; value: string; onChange: (id: string, name?: string) => void
}) {
  const qc = useQueryClient()
  const toast = useToast()
  const [adding, setAdding] = useState(false)
  const [name, setName] = useState('')
  const add = useMutation({
    mutationFn: () => api<{ id: string; message: string }>(`/centre/${slug}/subjects`, { method: 'POST', body: { name, archived: false } }),
    onSuccess: async r => {
      await qc.invalidateQueries({ queryKey: tq(slug, 'subjects') })
      toast(r.message); onChange(r.id, name.trim()); setName(''); setAdding(false)
    },
    onError: e => toast(e instanceof Error ? e.message : 'Could not add the subject', 'error'),
  })
  const options = subjects.filter(s => !s.archived || s.id === value)
  return (
    <Field label="Subject" hint={adding ? undefined : 'Chosen from your list, so every class spells it the same way.'}>
      <select className={inputCls} required value={value} onChange={e => onChange(e.target.value)} disabled={loading}>
        <option value="">Choose a subject…</option>
        {options.map(s => <option key={s.id} value={s.id}>{s.name}{s.archived ? ' (archived)' : ''}</option>)}
      </select>
      {adding ? (
        <div className="mt-2 flex gap-2">
          <input className={inputCls} autoFocus maxLength={60} value={name} onChange={e => setName(e.target.value)} placeholder="New subject"
            aria-label="New subject name"
            onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); if (name.trim()) add.mutate() } }} />
          <Button type="button" size="sm" className="shrink-0" loading={add.isPending} disabled={!name.trim()} onClick={() => add.mutate()}>Add</Button>
          <Button type="button" size="sm" variant="ghost" className="shrink-0" onClick={() => { setAdding(false); setName('') }}>Cancel</Button>
        </div>
      ) : (
        <p className="mt-1.5 flex flex-wrap gap-x-3 text-xs">
          <button type="button" className="inline-flex items-center gap-1 font-medium text-primary hover:underline" onClick={() => setAdding(true)}><Plus className="size-3" />Add a subject</button>
          <Link className="font-medium text-primary hover:underline" to={`${base(slug)}/subjects`}>Manage subjects</Link>
        </p>
      )}
    </Field>
  )
}

/** Choose where the class is held from the venues and rooms the owner manages (archived ones only if the class already uses them). */
function RoomPicker({ venues, loading, value, capacity, slug, onChange }: {
  venues: Venue[]; loading: boolean; value: string; capacity: number; slug: string; onChange: (id: string) => void
}) {
  const groups = venues
    .map(v => ({ v, rooms: v.rooms.filter(r => r.id === value || (!v.archived && !r.archived)) }))
    .filter(g => g.rooms.length > 0)
  const chosen = venues.flatMap(v => v.rooms.map(r => ({ r, v }))).find(x => x.r.id === value)
  const tooSmall = chosen?.r.capacity != null && capacity > chosen.r.capacity
  return (
    <Field label="Room (optional)" hint={groups.length === 0 && !loading ? undefined : chosen?.v.address ?? undefined}>
      <select className={inputCls} value={value} onChange={e => onChange(e.target.value)} disabled={loading}>
        <option value="">No room yet</option>
        {groups.map(({ v, rooms }) => (
          <optgroup key={v.id} label={v.archived ? `${v.name} (archived)` : v.name}>
            {rooms.map(r => <option key={r.id} value={r.id}>{r.name}{r.capacity ? ` (fits ${r.capacity})` : ''}{r.archived ? ' (archived)' : ''}</option>)}
          </optgroup>
        ))}
      </select>
      {tooSmall && <p className="mt-1.5 text-xs text-warning-soft-foreground">This class allows {capacity} students but {chosen!.r.name} fits {chosen!.r.capacity}.</p>}
      <p className="mt-1.5 text-xs text-muted-foreground">
        {groups.length === 0 && !loading ? 'No rooms yet. ' : ''}<Link className="font-medium text-primary hover:underline" to={`${base(slug)}/venues`}>Manage venues and rooms</Link>
      </p>
    </Field>
  )
}

function AddTeacher({ slug }: { slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const teachers = useQuery({ queryKey: tq(slug, 'teachers'), queryFn: () => api<Teacher[]>(`/centre/${slug}/teachers`) })
  const [open, setOpen] = useState(false)
  const [name, setName] = useState('')
  const [bio, setBio] = useState('')
  const add = useMutation({
    mutationFn: () => api(`/centre/${slug}/teachers`, { method: 'POST', body: { name, bio: bio || null, photoUrl: null } }),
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
