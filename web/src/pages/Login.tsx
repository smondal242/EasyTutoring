import { useState, type FormEvent } from 'react'
import { CalendarCheck, GraduationCap, LineChart, MailCheck, Sparkles, TrendingUp } from 'lucide-react'
import { api } from '../api'
import { Button, ErrorBox, Field, inputCls } from '../ui'
import { ThemeToggle } from '../theme'

const perks = [
  { icon: CalendarCheck, title: 'Bookings that run themselves', text: 'Capacity-safe enrolment, changes and cancellations in a tap.' },
  { icon: Sparkles, title: 'Waitlist that fills every seat', text: 'When a place opens, the next family is offered it automatically.' },
  { icon: LineChart, title: 'Know how every child is doing', text: 'Progress, homework and results at a glance (coming soon).' },
]

export default function Login() {
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [devLink, setDevLink] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const expired = new URLSearchParams(location.search).get('error') === 'expired'

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true); setError(null)
    try {
      const res = await api<{ devLink?: string | null }>('/auth/request-link', { method: 'POST', body: { email } })
      setDevLink(res.devLink ?? null)
      setSent(true)
    } catch (err) { setError(err) } finally { setBusy(false) }
  }

  return (
    <div className="grid min-h-dvh lg:grid-cols-[1.1fr_1fr]">
      {/* Brand panel */}
      <section className="hero-gradient relative flex flex-col justify-between overflow-hidden px-6 pb-10 pt-8 text-white lg:p-14">
        <div className="flex items-center gap-3">
          <span className="grid size-11 place-items-center rounded-2xl bg-white/15 ring-1 ring-white/25 backdrop-blur"><GraduationCap className="size-6" /></span>
          <span className="text-lg font-bold tracking-tight">EasyTutoring</span>
        </div>
        <div className="my-10 max-w-lg lg:my-0">
          <p className="mb-3 inline-flex items-center gap-1.5 rounded-full bg-white/15 px-3 py-1 text-xs font-semibold ring-1 ring-white/25 backdrop-blur">
            <TrendingUp className="size-3.5" /> Built for private coaching centres
          </p>
          <h1 className="text-3xl font-bold leading-tight tracking-tight sm:text-4xl lg:text-5xl">Classes, bookings and progress, beautifully simple.</h1>
          <ul className="mt-8 hidden space-y-5 sm:block">
            {perks.map(({ icon: Icon, title, text }) => (
              <li key={title} className="flex gap-4">
                <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-white/15 ring-1 ring-white/20"><Icon className="size-5" /></span>
                <div><p className="font-semibold">{title}</p><p className="text-sm text-white/75">{text}</p></div>
              </li>
            ))}
          </ul>
        </div>
        <p className="hidden text-xs text-white/60 lg:block">Hosted in Australia. Your students' data stays private.</p>
      </section>

      {/* Sign-in panel */}
      <section className="relative flex items-center justify-center px-5 py-10">
        <div className="absolute right-4 top-4"><ThemeToggle /></div>
        <div className="animate-rise w-full max-w-sm">
          {sent ? (
            <div className="text-center">
              <span className="mx-auto mb-5 grid size-16 place-items-center rounded-full bg-success-soft text-success-soft-foreground"><MailCheck className="size-8" /></span>
              <h2 className="text-2xl font-bold tracking-tight">Check your email</h2>
              <p className="mt-2 text-sm text-muted-foreground">
                If <b className="text-foreground">{email}</b> is registered with a centre, we have sent a sign-in link. It works once and expires in 20 minutes.
              </p>
              {devLink && (
                <a href={devLink} className="mt-5 block rounded-2xl border border-dashed bg-muted/60 p-4 text-left text-xs text-muted-foreground transition hover:bg-muted">
                  <b className="text-foreground">Developer mode</b><br />No email needed locally: <span className="font-semibold text-primary underline">open your sign-in link</span>
                </a>
              )}
              <Button variant="ghost" className="mt-4" onClick={() => setSent(false)}>Use a different email</Button>
            </div>
          ) : (
            <form onSubmit={submit} className="space-y-5">
              <div>
                <h2 className="text-2xl font-bold tracking-tight sm:text-3xl">Welcome back</h2>
                <p className="mt-1.5 text-sm text-muted-foreground">Enter your email and we will send you a secure sign-in link. No password needed.</p>
              </div>
              {expired && <p className="rounded-2xl bg-warning-soft p-3 text-sm text-warning-soft-foreground">That link has expired or was already used. Request a new one.</p>}
              <Field label="Email address">
                <input className={inputCls} type="email" required autoFocus autoComplete="email" inputMode="email"
                  value={email} onChange={e => setEmail(e.target.value)} placeholder="you@example.com" />
              </Field>
              {error != null && <ErrorBox error={error} />}
              <Button type="submit" size="lg" className="w-full" loading={busy}>{busy ? 'Sending…' : 'Email me a sign-in link'}</Button>
            </form>
          )}
        </div>
      </section>
    </div>
  )
}
