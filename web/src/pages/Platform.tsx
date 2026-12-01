import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Building2, GraduationCap, History, LogOut, Mail, ShieldCheck, UserPlus, Users } from 'lucide-react'
import { api, ApiError, type PlatformAuditItem, type PlatformCentre, type PlatformResult } from '../api'
import { useMe } from '../hooks'
import { ThemeToggle } from '../theme'
import { Avatar, Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, StatTile, inputCls, useToast } from '../ui'

/** Same rule as the server's SlugRules.FromName: "Young Minds Academy" becomes "young-minds-academy". */
const suggestSlug = (name: string) =>
  name.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 40).replace(/-+$/, '')

const ago = (iso: string | null) => {
  if (!iso) return 'No activity yet'
  const days = Math.floor((Date.now() - new Date(iso).getTime()) / 86_400_000)
  return days <= 0 ? 'Today' : days === 1 ? 'Yesterday' : `${days} days ago`
}

const ACTIONS: Record<string, string> = {
  'centre.created': 'Created centre',
  'centre.owner_added': 'Added an owner to',
  'centre.owner_link_resent': 'Resent the owner sign-in link for',
}

const needsReauth = (e: unknown) => e instanceof ApiError && e.status === 401

/** For the people who run EasyTutoring itself. Counts only: no teacher, parent or student details exist on this page. */
export default function Platform() {
  const me = useMe()
  const qc = useQueryClient()
  const centres = useQuery({ queryKey: ['platform', 'centres'], retry: false, queryFn: () => api<PlatformCentre[]>('/platform/centres') })
  const audit = useQuery({ queryKey: ['platform', 'audit'], retry: false, queryFn: () => api<PlatformAuditItem[]>('/platform/audit?limit=15') })
  const refresh = () => qc.invalidateQueries({ queryKey: ['platform'] })

  async function signOut() {
    await api('/auth/logout', { method: 'POST' })
    qc.clear()
    location.href = '/login'
  }

  const totals = (centres.data ?? []).reduce((t, c) => ({ teachers: t.teachers + c.teachers, students: t.students + c.students }), { teachers: 0, students: 0 })

  return (
    <div className="mx-auto w-full max-w-5xl px-4 pb-16 pt-6 md:px-8 md:pt-10">
      <div className="mb-6 flex items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <span className="hero-gradient grid size-10 place-items-center rounded-xl text-white shadow-pop"><ShieldCheck className="size-5" /></span>
          <div className="min-w-0">
            <p className="text-sm font-bold leading-tight">EasyTutoring platform</p>
            <p className="truncate text-xs text-muted-foreground">{me.data?.email}</p>
          </div>
        </div>
        <div className="flex items-center gap-1.5">
          <ThemeToggle />
          <button onClick={signOut} aria-label="Sign out" title="Sign out"
            className="grid size-9 place-items-center rounded-full text-muted-foreground hover:bg-muted"><LogOut className="size-4" /></button>
        </div>
      </div>

      <PageTitle sub="Create centres and owners, and see how each one is growing. Counts only: student, teacher and parent details are never shown here.">
        Platform
      </PageTitle>

      {(needsReauth(centres.error) || needsReauth(audit.error)) ? (
        <Card className="space-y-3 p-5">
          <p className="font-semibold">Please sign in again</p>
          <p className="text-sm text-muted-foreground">The platform area needs a sign-in from the last 8 hours. Sign out, then request a new link.</p>
          <Button onClick={signOut}>Sign out and sign in again</Button>
        </Card>
      ) : (
        <div className="space-y-8">
          <div className="grid grid-cols-3 gap-3">
            <StatTile icon={Building2} label="Centres" value={String(centres.data?.length ?? 0)} />
            <StatTile icon={GraduationCap} label="Teachers" value={String(totals.teachers)} tone="success" />
            <StatTile icon={Users} label="Students" value={String(totals.students)} tone="warning" />
          </div>

          <NewCentre onDone={refresh} />

          <section>
            <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight">Centres {centres.data && <Badge tone="neutral">{centres.data.length}</Badge>}</h2>
            {centres.isLoading && <Loading />}
            {centres.error && <ErrorBox error={centres.error} />}
            {centres.data?.length === 0 && <Empty icon={Building2} title="No centres yet" hint="Create the first one above." />}
            <div className="space-y-3">
              {centres.data?.map(c => <CentreCard key={c.id} c={c} onDone={refresh} />)}
            </div>
          </section>

          <section>
            <h2 className="mb-3 flex items-center gap-2 text-lg font-bold tracking-tight"><History className="size-5 text-primary" />Recent activity</h2>
            {audit.data?.length === 0 && <p className="text-sm text-muted-foreground">Nothing yet.</p>}
            <Card className="divide-y">
              {audit.data?.map(a => (
                <div key={a.id} className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-0.5 px-4 py-3 text-sm">
                  <p><span className="font-medium">{a.actor}</span> {ACTIONS[a.action] ?? a.action} <span className="font-medium">{a.centreName ?? 'a centre'}</span>{a.detail && <span className="text-muted-foreground"> ({a.detail})</span>}</p>
                  <time className="text-xs text-muted-foreground" dateTime={a.at}>{new Intl.DateTimeFormat('en-AU', { timeZone: 'Australia/Sydney', day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' }).format(new Date(a.at))}</time>
                </div>
              ))}
            </Card>
          </section>
        </div>
      )}
    </div>
  )
}

function DevLink({ link }: { link: string | null | undefined }) {
  if (!link) return null
  return (
    <p className="rounded-xl bg-muted p-3 text-xs text-muted-foreground">
      Development only (no email is sent on this machine): <a className="break-all font-medium text-primary underline" href={link}>open the sign-in link</a>.
      Opening it signs you in as that person, so use a private window.
    </p>
  )
}

function NewCentre({ onDone }: { onDone: () => void }) {
  const toast = useToast()
  const empty = { name: '', slug: '', ownerName: '', ownerEmail: '' }
  const [f, setF] = useState(empty)
  const [slugTouched, setSlugTouched] = useState(false)
  const [devLink, setDevLink] = useState<string | null>(null)
  const slug = slugTouched ? f.slug : suggestSlug(f.name)

  const create = useMutation({
    mutationFn: () => api<PlatformResult>('/platform/centres', { method: 'POST', body: { ...f, slug } }),
    onSuccess: r => { toast(r.message); setDevLink(r.devLink ?? null); setF(empty); setSlugTouched(false); onDone() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not create the centre', 'error'),
  })

  return (
    <form onSubmit={(e: FormEvent) => { e.preventDefault(); create.mutate() }}>
      <Card className="animate-rise space-y-4 p-5">
        <h2 className="flex items-center gap-2 font-semibold"><Building2 className="size-4 text-primary" />Add a centre</h2>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Centre name"><input className={inputCls} required maxLength={100} value={f.name} onChange={e => setF({ ...f, name: e.target.value })} placeholder="Young Minds Academy" /></Field>
          <Field label="Web address" hint={`${location.host}/${slug || 'your-centre'}`}>
            <input className={inputCls} value={slug} minLength={3} maxLength={40} onChange={e => { setSlugTouched(true); setF({ ...f, slug: e.target.value.toLowerCase() }) }} placeholder="young-minds" />
          </Field>
          <Field label="Owner name"><input className={inputCls} required maxLength={100} value={f.ownerName} onChange={e => setF({ ...f, ownerName: e.target.value })} /></Field>
          <Field label="Owner email" hint="They sign in with a link sent here. No password."><input className={inputCls} type="email" required value={f.ownerEmail} onChange={e => setF({ ...f, ownerEmail: e.target.value })} /></Field>
        </div>
        {create.error && <ErrorBox error={create.error} />}
        <DevLink link={devLink} />
        <Button type="submit" loading={create.isPending}>Create centre and email the owner</Button>
      </Card>
    </form>
  )
}

function CentreCard({ c, onDone }: { c: PlatformCentre; onDone: () => void }) {
  const toast = useToast()
  const [adding, setAdding] = useState(false)
  const [owner, setOwner] = useState({ name: '', email: '' })
  const [devLink, setDevLink] = useState<string | null>(null)

  const addOwner = useMutation({
    mutationFn: () => api<PlatformResult>(`/platform/centres/${c.id}/owners`, { method: 'POST', body: owner }),
    onSuccess: r => { toast(r.message); setDevLink(r.devLink ?? null); setAdding(false); setOwner({ name: '', email: '' }); onDone() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not add the owner', 'error'),
  })
  const resend = useMutation({
    mutationFn: () => api<PlatformResult>(`/platform/centres/${c.id}/resend-owner-link`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); setDevLink(r.devLink ?? null); onDone() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not send the link', 'error'),
  })

  const counts: [string, number][] = [['Teachers', c.teachers], ['Students', c.students], ['Families', c.families], ['Active classes', c.activeClasses]]

  return (
    <Card className="animate-rise space-y-4 p-4 sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <p className="truncate text-lg font-bold tracking-tight">{c.name}</p>
          <p className="truncate text-sm text-muted-foreground">/{c.slug}</p>
        </div>
        <Badge tone={c.lastActivity ? 'success' : 'neutral'}>{ago(c.lastActivity)}</Badge>
      </div>

      <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {counts.map(([label, n]) => (
          <div key={label} className="rounded-xl bg-muted/60 p-3">
            <dt className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">{label}</dt>
            <dd className="tabular mt-0.5 text-2xl font-bold">{n}</dd>
          </div>
        ))}
      </dl>

      <div className="space-y-2 border-t pt-3">
        <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">{c.owners.length === 1 ? 'Owner' : 'Owners'}</p>
        {c.owners.length === 0 && <p className="text-sm text-muted-foreground">No owner yet.</p>}
        {c.owners.map(o => (
          <div key={o.userId} className="flex items-center gap-3">
            <Avatar name={o.name} size={32} />
            <div className="min-w-0"><p className="truncate text-sm font-medium">{o.name}</p><p className="truncate text-xs text-muted-foreground">{o.email}</p></div>
          </div>
        ))}
        <div className="flex flex-wrap gap-2 pt-1">
          <Button size="sm" variant="soft" onClick={() => setAdding(a => !a)}><UserPlus />Add an owner</Button>
          {c.owners.length > 0 && <Button size="sm" variant="ghost" loading={resend.isPending} onClick={() => resend.mutate()}><Mail />Resend sign-in link</Button>}
        </div>
        {adding && (
          <form className="flex flex-col gap-2 pt-1 sm:flex-row" onSubmit={(e: FormEvent) => { e.preventDefault(); addOwner.mutate() }}>
            <input className={inputCls} required autoFocus maxLength={100} placeholder="Name" aria-label="New owner's name" value={owner.name} onChange={e => setOwner({ ...owner, name: e.target.value })} />
            <input className={inputCls} type="email" required placeholder="owner@example.com" aria-label="New owner's email" value={owner.email} onChange={e => setOwner({ ...owner, email: e.target.value })} />
            <Button type="submit" loading={addOwner.isPending}>Add</Button>
          </form>
        )}
        <DevLink link={devLink} />
      </div>
    </Card>
  )
}
