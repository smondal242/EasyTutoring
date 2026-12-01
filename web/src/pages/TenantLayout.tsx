import { NavLink, Navigate, Outlet } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Bell, BookOpen, CalendarDays, GraduationCap, LayoutDashboard, LibraryBig, LogOut, MapPin, Users, Wallet, type LucideIcon } from 'lucide-react'
import { api, type NotificationItem } from '../api'
import { base, tq, useMe, useSlug } from '../hooks'
import { Avatar, Loading } from '../ui'
import { ThemeToggle } from '../theme'
import { cn } from '../lib/utils'

export default function TenantLayout() {
  const slug = useSlug()
  const me = useMe()
  const qc = useQueryClient()
  const tenant = me.data?.tenants.find(t => t.slug === slug)

  const notes = useQuery({
    queryKey: tq(slug, 'notifications'),
    enabled: !!tenant,
    refetchInterval: 30_000,
    queryFn: () => api<{ unread: number; items: NotificationItem[] }>(`/centre/${slug}/notifications`),
  })

  if (me.isLoading) return <div className="mx-auto max-w-3xl p-6"><Loading /></div>
  if (!tenant) return <Navigate to="/" replace />

  const isOwner = tenant.role === 'Owner'
  const links: { path: string; label: string; icon: LucideIcon }[] = tenant.role === 'Teacher'
    ? [
        { path: '', label: 'Today', icon: LayoutDashboard },
        { path: 'teach', label: 'My classes', icon: BookOpen },
        { path: 'curricula', label: 'Curricula', icon: LibraryBig },
        { path: 'notifications', label: 'Alerts', icon: Bell },
      ]
    : isOwner
    ? [
        { path: '', label: 'Today', icon: LayoutDashboard },
        { path: 'classes', label: 'Classes', icon: CalendarDays },
        { path: 'families', label: 'Families', icon: Users },
        { path: 'venues', label: 'Venues', icon: MapPin },
        { path: 'fees', label: 'Fees', icon: Wallet },
        { path: 'notifications', label: 'Alerts', icon: Bell },
      ]
    : [
        { path: '', label: 'My kids', icon: GraduationCap },
        { path: 'classes', label: 'Classes', icon: CalendarDays },
        { path: 'notifications', label: 'Alerts', icon: Bell },
      ]
  const unread = notes.data?.unread ?? 0
  const to = (p: string) => (p ? `${base(slug)}/${p}` : base(slug))

  async function logout() {
    await api('/auth/logout', { method: 'POST' })
    qc.clear()
    location.href = '/login'
  }

  const Badge = ({ n }: { n: number }) => n > 0
    ? <span className="tabular absolute -right-2 -top-1.5 grid h-[18px] min-w-[18px] place-items-center rounded-full bg-danger px-1 text-[10px] font-bold text-white ring-2 ring-background">{n > 9 ? '9+' : n}</span>
    : null

  return (
    <div className="min-h-dvh md:pl-64 print:pl-0">
      {/* ---------- Desktop sidebar ---------- */}
      <aside className="fixed inset-y-0 left-0 z-30 hidden w-64 flex-col border-r bg-card/60 p-4 backdrop-blur md:flex print:hidden">
        <div className="flex items-center gap-3 px-2 py-2">
          <span className="hero-gradient grid size-10 place-items-center rounded-xl text-white shadow-pop"><GraduationCap className="size-5" /></span>
          <div className="min-w-0">
            <p className="truncate text-sm font-bold leading-tight">{tenant.name}</p>
            <p className="text-xs text-muted-foreground">{isOwner ? 'Owner workspace' : tenant.role === 'Teacher' ? 'Teacher workspace' : 'Parent portal'}</p>
          </div>
        </div>
        <nav aria-label="Main" className="mt-6 flex flex-col gap-1">
          {links.map(({ path, label, icon: Icon }) => (
            <NavLink key={path} to={to(path)} end={path === ''}
              className={({ isActive }) => cn('group flex h-11 items-center gap-3 rounded-xl px-3 text-sm font-medium transition',
                isActive ? 'bg-primary-soft text-primary-soft-foreground' : 'text-muted-foreground hover:bg-muted hover:text-foreground')}>
              <span className="relative"><Icon className="size-[18px]" />{label === 'Alerts' && <Badge n={unread} />}</span>
              {label}
            </NavLink>
          ))}
        </nav>
        <div className="mt-auto space-y-3">
          <ThemeToggle className="w-full justify-between" />
          <div className="flex items-center gap-3 rounded-xl border bg-card p-2.5">
            <Avatar name={me.data!.name} size={36} />
            <div className="min-w-0 flex-1">
              <p className="truncate text-sm font-semibold">{me.data!.name}</p>
              <p className="truncate text-xs text-muted-foreground">{me.data!.email}</p>
            </div>
            <button onClick={logout} aria-label="Sign out" title="Sign out" className="grid size-8 place-items-center rounded-lg text-muted-foreground hover:bg-muted hover:text-foreground">
              <LogOut className="size-4" />
            </button>
          </div>
        </div>
      </aside>

      {/* ---------- Mobile top bar ---------- */}
      <header className="glass sticky top-0 z-20 flex items-center justify-between border-b px-4 py-2.5 pt-[calc(env(safe-area-inset-top)+0.625rem)] md:hidden print:hidden">
        <div className="flex min-w-0 items-center gap-2.5">
          <span className="hero-gradient grid size-9 shrink-0 place-items-center rounded-xl text-white"><GraduationCap className="size-[18px]" /></span>
          <div className="min-w-0">
            <p className="truncate text-sm font-bold leading-tight">{tenant.name}</p>
            <p className="text-[11px] text-muted-foreground">{tenant.role}</p>
          </div>
        </div>
        <div className="flex items-center gap-1.5">
          <ThemeToggle />
          <button onClick={logout} aria-label="Sign out" className="grid size-9 place-items-center rounded-full text-muted-foreground hover:bg-muted"><LogOut className="size-4" /></button>
        </div>
      </header>

      <main className="mx-auto w-full max-w-4xl px-4 pb-28 pt-6 md:px-8 md:pb-12 md:pt-10 print:max-w-none print:p-0"><Outlet /></main>

      {/* ---------- Mobile bottom tab bar ---------- */}
      <nav aria-label="Main" className="glass safe-bottom fixed inset-x-0 bottom-0 z-30 border-t md:hidden print:hidden">
        <ul className="mx-auto flex max-w-md px-2 pt-1.5">
          {links.map(({ path, label, icon: Icon }) => (
            <li key={path} className="flex-1">
              <NavLink to={to(path)} end={path === ''}
                className={({ isActive }) => cn('flex min-h-14 flex-col items-center justify-center gap-0.5 rounded-xl text-[11px] font-medium transition',
                  isActive ? 'text-primary' : 'text-muted-foreground')}>
                {({ isActive }) => (
                  <>
                    <span className={cn('relative grid h-7 w-14 place-items-center rounded-full transition', isActive && 'bg-primary-soft')}>
                      <Icon className="size-5" />
                      {label === 'Alerts' && <Badge n={unread} />}
                    </span>
                    {label}
                  </>
                )}
              </NavLink>
            </li>
          ))}
        </ul>
      </nav>
    </div>
  )
}
