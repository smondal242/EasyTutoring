import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { UserPlus, Users } from 'lucide-react'
import { api, type Student } from '../api'
import { tq, useSlug } from '../hooks'
import { Avatar, Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, inputCls, useToast } from '../ui'

export default function Families() {
  const slug = useSlug()
  const qc = useQueryClient()
  const toast = useToast()
  const students = useQuery({ queryKey: tq(slug, 'students'), queryFn: () => api<Student[]>(`/c/${slug}/students`) })
  const [f, setF] = useState({ email: '', name: '', studentFirstName: '', yearLevel: '' })

  const invite = useMutation({
    mutationFn: () => api(`/c/${slug}/parents`, { method: 'POST', body: { ...f, yearLevel: f.yearLevel || null } }),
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
