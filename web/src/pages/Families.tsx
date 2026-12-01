import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { GraduationCap, KeyRound, UserPlus, Users } from 'lucide-react'
import { api, type Student, type TeacherInfo } from '../api'
import { tq, useSlug } from '../hooks'
import { Avatar, Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, inputCls, useToast } from '../ui'

export default function Families() {
  const slug = useSlug()
  const qc = useQueryClient()
  const toast = useToast()
  const students = useQuery({ queryKey: tq(slug, 'students'), queryFn: () => api<Student[]>(`/centre/${slug}/students`) })
  const [f, setF] = useState({ email: '', name: '', studentFirstName: '', yearLevel: '' })

  const invite = useMutation({
    mutationFn: () => api(`/centre/${slug}/parents`, { method: 'POST', body: { ...f, yearLevel: f.yearLevel || null } }),
    onSuccess: () => {
      toast(`${f.name} added. A sign-in link was sent to ${f.email}.`)
      setF({ email: '', name: '', studentFirstName: '', yearLevel: '' })
      qc.invalidateQueries({ queryKey: ['t', slug] })
    },
    onError: e => toast(e instanceof Error ? e.message : 'Could not add family', 'error'),
  })

  return (
    <div className="space-y-6">
      <PageTitle sub="Add a parent and child. They sign in by email to manage their own bookings.">Families</PageTitle>

      <div className="grid gap-6 lg:grid-cols-[1fr_1.1fr]">
        <form onSubmit={(e: FormEvent) => { e.preventDefault(); invite.mutate() }}>
          <Card className="animate-rise space-y-4 p-5">
            <h2 className="flex items-center gap-2 font-semibold"><UserPlus className="size-4 text-primary" />Add a family</h2>
            <Field label="Parent name"><input className={inputCls} required value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></Field>
            <Field label="Parent email"><input className={inputCls} type="email" required value={f.email} onChange={e => setF({ ...f, email: e.target.value })} /></Field>
            <div className="grid grid-cols-2 gap-3">
              <Field label="Child first name"><input className={inputCls} required value={f.studentFirstName} onChange={e => setF({ ...f, studentFirstName: e.target.value })} /></Field>
              <Field label="Year level"><input className={inputCls} value={f.yearLevel} onChange={e => setF({ ...f, yearLevel: e.target.value })} placeholder="Year 5" /></Field>
            </div>
            {invite.error && <ErrorBox error={invite.error} />}
            <Button type="submit" className="w-full" loading={invite.isPending}>Add family and send sign-in link</Button>
          </Card>
        </form>

        <section className="lg:order-last lg:col-span-2"><TeachersCard slug={slug} /></section>

        <section>
          <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight">Students {students.data && <Badge tone="neutral">{students.data.length}</Badge>}</h2>
          {students.isLoading && <Loading />}
          {students.error && <ErrorBox error={students.error} />}
          {students.data?.length === 0 && <Empty title="No students yet" icon={Users} hint="Add your first family on the left." />}
          <div className="space-y-3">
            {students.data?.map(s => (
              <Card key={s.id} className="animate-rise flex items-center gap-3 p-4">
                <Avatar name={s.firstName} size={44} />
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2">
                    <p className="truncate font-semibold">{s.firstName}</p>
                    {s.yearLevel && <Badge tone="primary">{s.yearLevel}</Badge>}
                  </div>
                  <p className="truncate text-sm text-muted-foreground">
                    {s.enrolments.length ? s.enrolments.map(e => e.title).join(', ') : 'No classes yet'}
                    {s.waitlist.length > 0 && ` · waitlist: ${s.waitlist.map(w => w.title).join(', ')}`}
                  </p>
                </div>
              </Card>
            ))}
          </div>
        </section>
      </div>
    </div>
  )
}

/** Owner: which teachers can sign in, and an invite form for the rest (or to change a teacher's login email). */
function TeachersCard({ slug }: { slug: string }) {
  const qc = useQueryClient()
  const toast = useToast()
  const teachers = useQuery({ queryKey: tq(slug, 'teachers'), queryFn: () => api<TeacherInfo[]>(`/centre/${slug}/teachers`) })
  const [open, setOpen] = useState<string | null>(null)
  const [email, setEmail] = useState('')
  const invite = useMutation({
    mutationFn: (id: string) => api<{ message: string }>(`/centre/${slug}/teachers/${id}/invite`, { method: 'POST', body: { email } }),
    onSuccess: r => { toast(r.message); setOpen(null); setEmail(''); qc.invalidateQueries({ queryKey: ['t', slug] }) },
    onError: e => toast(e instanceof Error ? e.message : 'Could not invite', 'error'),
  })

  return (
    <div>
      <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight"><GraduationCap className="size-5 text-primary" />Teachers</h2>
      <p className="-mt-2 mb-3 text-sm text-muted-foreground">Teachers who can sign in see their own classes: students, homework, curriculum and lesson wrap-ups. Add new teachers from Add class.</p>
      {teachers.isLoading && <Loading />}
      <div className="grid gap-3 md:grid-cols-2">
        {teachers.data?.map(t => (
          <Card key={t.id} className="animate-rise p-4">
            <div className="flex items-center gap-3">
              <Avatar name={t.name} size={40} />
              <div className="min-w-0 flex-1">
                <p className="truncate font-semibold">{t.name}</p>
                <p className="truncate text-sm text-muted-foreground">{t.hasLogin ? t.email : 'Cannot sign in yet'}</p>
              </div>
              {t.hasLogin ? <Badge tone="success">Can sign in</Badge> : null}
              {open !== t.id && (
                <Button size="sm" variant={t.hasLogin ? 'ghost' : 'soft'} onClick={() => { setOpen(t.id); setEmail(t.email ?? '') }}>
                  <KeyRound />{t.hasLogin ? 'Change' : 'Invite'}
                </Button>
              )}
            </div>
            {open === t.id && (
              <form className="mt-3 flex flex-col gap-2 border-t pt-3 sm:flex-row" onSubmit={(e: FormEvent) => { e.preventDefault(); invite.mutate(t.id) }}>
                <input className={inputCls} type="email" required autoFocus value={email} onChange={e => setEmail(e.target.value)} placeholder="teacher@example.com" aria-label={`${t.name}'s email`} />
                <Button type="submit" loading={invite.isPending}>Send sign-in link</Button>
                <Button type="button" variant="ghost" onClick={() => setOpen(null)}>Cancel</Button>
              </form>
            )}
          </Card>
        ))}
      </div>
    </div>
  )
}
