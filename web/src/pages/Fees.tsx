import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { BellRing, CircleAlert, CircleCheck, HandCoins, Undo2, Users, Wallet } from 'lucide-react'
import { ago, api, money, type FamilyFees, type FeesSummary, firstName } from '../api'
import { useAction } from '../actions'
import { tq, useSlug } from '../hooks'
import { Avatar, Badge, Button, Card, Empty, ErrorBox, Loading, PageTitle, StatTile, useConfirm } from '../ui'
import { cn } from '../lib/utils'

type Filter = 'owing' | 'paid' | 'all'
const DAY_MS = 24 * 60 * 60 * 1000

/** Owner view: who has paid (green), who owes and how much (red), with a gentle reminder per family. */
export default function Fees() {
  const slug = useSlug()
  const fees = useQuery({ queryKey: tq(slug, 'fees'), queryFn: () => api<FeesSummary>(`/centre/${slug}/fees`) })
  const [filter, setFilter] = useState<Filter>('owing')

  if (fees.isLoading) return <Loading />
  if (fees.error) return <ErrorBox error={fees.error} />
  const s = fees.data!
  const shown = s.families.filter(f => filter === 'all' || f.status === filter)
  const withClasses = s.familiesPaid + s.familiesOwing

  return (
    <div className="space-y-5">
      <PageTitle sub="Families pay the centre directly. Mark fees as paid when the money arrives, and send a friendly reminder when it has not.">
        Fees
      </PageTitle>

      <div className="grid gap-4 sm:grid-cols-3">
        <StatTile icon={CircleAlert} tone="warning" label="Outstanding" value={money(s.totalOutstandingCents)}
          sub={`${s.familiesOwing} famil${s.familiesOwing === 1 ? 'y' : 'ies'} still to pay`} />
        <StatTile icon={Wallet} tone="success" label="Collected" value={money(s.totalPaidCents)} sub={`of ${money(s.totalFeeCents)} this term`} />
        <StatTile icon={Users} label="Fully paid" value={`${s.familiesPaid} of ${withClasses}`} sub="families with classes" />
      </div>

      <div className="flex gap-2" role="tablist" aria-label="Filter families">
        {([['owing', `Owing (${s.familiesOwing})`], ['paid', `Paid (${s.familiesPaid})`], ['all', `All (${s.families.length})`]] as const).map(([k, label]) => (
          <Button key={k} role="tab" aria-selected={filter === k} size="sm" variant={filter === k ? 'default' : 'outline'} onClick={() => setFilter(k)}>{label}</Button>
        ))}
      </div>

      {shown.length === 0 && (
        <Empty icon={filter === 'owing' ? CircleCheck : Users}
          title={filter === 'owing' ? 'Everyone is paid up' : filter === 'paid' ? 'No fully paid families yet' : 'No families yet'}
          hint={filter === 'owing' ? 'Nice. No fees are outstanding right now.' : 'Families appear here once their children are enrolled.'} />
      )}

      <div className="grid gap-4 xl:grid-cols-2">
        {shown.map(f => <FamilyCard key={f.userId} f={f} slug={slug} />)}
      </div>
    </div>
  )
}

function StatusPill({ f }: { f: FamilyFees }) {
  if (f.status === 'paid')
    return <span className="inline-flex items-center gap-1.5 rounded-full bg-success-soft px-3 py-1 text-sm font-semibold text-success-soft-foreground"><CircleCheck className="size-4" />Paid</span>
  if (f.status === 'owing')
    return <span className="inline-flex items-center gap-1.5 rounded-full bg-danger-soft px-3 py-1 text-sm font-semibold text-danger-soft-foreground"><CircleAlert className="size-4" />{money(f.outstandingCents)} pending</span>
  return <Badge tone="neutral">No classes</Badge>
}

function FamilyCard({ f, slug }: { f: FamilyFees; slug: string }) {
  const act = useAction(slug)
  const confirm = useConfirm()
  const first = firstName(f.name)
  const owing = f.lines.filter(l => l.outstandingCents > 0)
  const remindedRecently = !!f.lastRemindedAt && Date.now() - new Date(f.lastRemindedAt).getTime() < DAY_MS

  const remind = async () => {
    const ok = await confirm({
      title: `Send ${first} a friendly reminder?`,
      description: `${first} gets an alert and an email listing ${owing.map(l => `${l.studentName}'s ${l.classTitle} (${money(l.outstandingCents)})`).join(', ')}. Total ${money(f.outstandingCents)}.`,
      confirmText: 'Send reminder',
    })
    if (ok) act.mutate({ path: `/fees/parents/${f.userId}/remind`, success: `Reminder sent to ${f.name}.` })
  }

  return (
    <Card className={cn('animate-rise flex flex-col overflow-hidden', f.status === 'owing' && 'border-danger-soft-foreground/25')}>
      <div className="flex items-center gap-3 p-4">
        <Avatar name={f.name} size={44} />
        <div className="min-w-0 flex-1">
          <p className="truncate font-semibold">{f.name}</p>
          <p className="truncate text-sm text-muted-foreground">{f.email}</p>
        </div>
        <StatusPill f={f} />
      </div>

      {f.lines.length > 0 && (
        <ul className="divide-y border-t">
          {f.lines.map(l => {
            const paid = l.outstandingCents === 0
            return (
              <li key={l.enrolmentId} className="flex items-center gap-3 px-4 py-3">
                <Avatar name={l.studentName} size={32} />
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-semibold">{l.studentName}</p>
                  <p className="truncate text-sm">{l.classTitle}</p>
                  <p className="text-xs text-muted-foreground">
                    {money(l.feeCents)} {l.priceNote}{l.paidCents > 0 && !paid ? ` · ${money(l.paidCents)} paid` : ''}
                  </p>
                </div>
                {paid ? (
                  <div className="flex items-center gap-1">
                    <span className="inline-flex items-center gap-1 text-sm font-semibold text-success-soft-foreground"><CircleCheck className="size-4" />Paid</span>
                    {l.lastPaymentId && (
                      <Button size="sm" variant="ghost" aria-label={`Undo ${l.studentName}'s last payment`} title="Undo last payment" disabled={act.isPending}
                        onClick={() => act.mutate({ path: `/fees/payments/${l.lastPaymentId}/undo`, success: `Payment for ${l.studentName} removed.` })}>
                        <Undo2 />
                      </Button>
                    )}
                  </div>
                ) : (
                  <div className="flex items-center gap-2">
                    <span className="tabular text-sm font-bold text-danger-soft-foreground">{money(l.outstandingCents)}</span>
                    <Button size="sm" variant="soft" disabled={act.isPending}
                      onClick={() => act.mutate({ path: `/fees/enrolments/${l.enrolmentId}/payments`, success: `${l.studentName}'s ${l.classTitle} fee marked as paid.` })}>
                      <HandCoins />Mark paid
                    </Button>
                  </div>
                )}
              </li>
            )
          })}
        </ul>
      )}

      {f.status === 'owing' && (
        <div className="mt-auto flex flex-wrap items-center justify-between gap-2 border-t bg-muted/40 px-4 py-3">
          <p className="text-xs text-muted-foreground">
            {f.lastRemindedAt ? `Last reminded ${ago(f.lastRemindedAt)}` : 'Not reminded yet'}
          </p>
          <Button size="sm" variant="outline" disabled={remindedRecently || act.isPending} onClick={remind}
            title={remindedRecently ? 'You can send another reminder 24 hours after the last one' : undefined}>
            <BellRing />{remindedRecently ? 'Reminded today' : 'Send gentle reminder'}
          </Button>
        </div>
      )}
    </Card>
  )
}
