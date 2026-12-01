import { firstName } from '../api'
import { Link, Navigate } from 'react-router-dom'
import { ChevronRight, GraduationCap, ShieldCheck } from 'lucide-react'
import { base, useMe } from '../hooks'
import { Avatar, Badge, Card, Empty, Loading } from '../ui'

export default function Landing() {
  const me = useMe()
  if (!me.data) return <div className="mx-auto max-w-md p-6"><Loading /></div>
  const tenants = me.data.tenants
  if (tenants.length === 1 && !me.data.isPlatformAdmin) return <Navigate to={base(tenants[0].slug)} replace />

  return (
    <main className="mx-auto max-w-md space-y-4 px-4 py-12">
      <div className="animate-rise text-center">
        <Avatar name={me.data.name} size={64} className="mx-auto mb-4" />
        <h1 className="text-2xl font-bold tracking-tight">Hi {firstName(me.data.name)}</h1>
        <p className="mt-1 text-muted-foreground">Choose a centre to continue</p>
      </div>
      {me.data.isPlatformAdmin && (
        <Link to="/platform" className="block">
          <Card className="animate-rise flex items-center gap-4 p-4 transition hover:-translate-y-0.5 hover:shadow-pop">
            <span className="hero-gradient grid size-12 shrink-0 place-items-center rounded-xl text-white"><ShieldCheck className="size-6" /></span>
            <div className="min-w-0 flex-1">
              <p className="truncate font-semibold">Platform</p>
              <Badge tone="warning" className="mt-1">Administrator</Badge>
            </div>
            <ChevronRight className="size-5 text-muted-foreground" />
          </Card>
        </Link>
      )}
      {tenants.length === 0 && !me.data.isPlatformAdmin && <Empty title="You are not linked to a centre yet" hint="Ask your centre to add your email address." icon={GraduationCap} />}
      {tenants.map(t => (
        <Link key={t.slug} to={base(t.slug)} className="block">
          <Card className="animate-rise flex items-center gap-4 p-4 transition hover:-translate-y-0.5 hover:shadow-pop">
            <span className="hero-gradient grid size-12 shrink-0 place-items-center rounded-xl text-white"><GraduationCap className="size-6" /></span>
            <div className="min-w-0 flex-1">
              <p className="truncate font-semibold">{t.name}</p>
              <Badge tone={t.role === 'Owner' ? 'primary' : 'neutral'} className="mt-1">{t.role}</Badge>
            </div>
            <ChevronRight className="size-5 text-muted-foreground" />
          </Card>
        </Link>
      ))}
    </main>
  )
}
