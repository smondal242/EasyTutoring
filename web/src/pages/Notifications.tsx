import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Bell, BellRing, Megaphone, NotebookPen, TrendingUp, CalendarClock, HandCoins, CalendarX, CheckCheck, CircleCheck, CircleX, Hourglass, ListPlus, Sparkles, type LucideIcon } from 'lucide-react'
import { api, fmtDateTime, type NotificationItem } from '../api'
import { tq, useSlug } from '../hooks'
import { Button, Card, Empty, ErrorBox, Loading, PageTitle } from '../ui'
import { cn } from '../lib/utils'

const kinds: Record<string, { icon: LucideIcon; cls: string }> = {
  enrolled: { icon: CircleCheck, cls: 'bg-success-soft text-success-soft-foreground' },
  cancelled: { icon: CircleX, cls: 'bg-danger-soft text-danger-soft-foreground' },
  waitlist_joined: { icon: ListPlus, cls: 'bg-primary-soft text-primary-soft-foreground' },
  seat_offered: { icon: Sparkles, cls: 'bg-warning-soft text-warning-soft-foreground' },
  offer_expired: { icon: Hourglass, cls: 'bg-muted text-muted-foreground' },
  class_updated: { icon: CalendarClock, cls: 'bg-primary-soft text-primary-soft-foreground' },
  announcement: { icon: Megaphone, cls: 'bg-primary-soft text-primary-soft-foreground' },
  progress_update: { icon: TrendingUp, cls: 'bg-success-soft text-success-soft-foreground' },
  homework_set: { icon: NotebookPen, cls: 'bg-primary-soft text-primary-soft-foreground' },
  fee_reminder: { icon: BellRing, cls: 'bg-warning-soft text-warning-soft-foreground' },
  payment_received: { icon: HandCoins, cls: 'bg-success-soft text-success-soft-foreground' },
  class_deleted: { icon: CalendarX, cls: 'bg-danger-soft text-danger-soft-foreground' },
}

export default function Notifications() {
  const slug = useSlug()
  const qc = useQueryClient()
  const q = useQuery({
    queryKey: tq(slug, 'notifications'),
    queryFn: () => api<{ unread: number; items: NotificationItem[] }>(`/centre/${slug}/notifications`),
  })
  const readAll = useMutation({
    mutationFn: () => api(`/centre/${slug}/notifications/read-all`, { method: 'POST', body: {} }),
    onSuccess: () => qc.invalidateQueries({ queryKey: tq(slug, 'notifications') }),
  })

  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const { items, unread } = q.data!

  return (
    <div className="mx-auto max-w-2xl space-y-5">
      <PageTitle sub="A record of every booking change and confirmation."
        action={unread > 0 ? <Button variant="soft" size="sm" onClick={() => readAll.mutate()}><CheckCheck />Mark all read</Button> : undefined}>
        Alerts
      </PageTitle>
      {items.length === 0 && <Empty title="Nothing here yet" icon={Bell} hint="Confirmations appear here after you book, change or cancel a class." />}
      <ul className="space-y-3">
        {items.map(n => {
          const { icon: Icon, cls } = kinds[n.type] ?? { icon: Bell, cls: 'bg-muted text-muted-foreground' }
          return (
            <li key={n.id}>
              <Card className={cn('animate-rise flex gap-3.5 p-4', !n.read && 'border-primary/40 bg-primary-soft/40')}>
                <span className={cn('grid size-10 shrink-0 place-items-center rounded-full', cls)}><Icon className="size-5" /></span>
                <div className="min-w-0 flex-1">
                  <div className="flex items-start justify-between gap-3">
                    <p className="font-semibold leading-snug">{n.title}</p>
                    <span className="flex shrink-0 items-center gap-1.5 text-xs text-muted-foreground">
                      {!n.read && <span className="size-2 rounded-full bg-primary" aria-label="Unread" />}{fmtDateTime(n.createdAt)}
                    </span>
                  </div>
                  <p className="mt-0.5 text-sm text-muted-foreground">{n.body}</p>
                </div>
              </Card>
            </li>
          )
        })}
      </ul>
    </div>
  )
}
