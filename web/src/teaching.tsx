import { CalendarClock, CircleCheck, CircleDashed, CircleDot, Download, FileText, Pencil, Sparkles, ThumbsUp, Trash2, TriangleAlert, X } from 'lucide-react'
import { fileSize, fileUrl, fmtDate, fmtDateTime, type HomeworkItem, type HomeworkStatus, type ProgressFlag, type TopicRow } from './api'
import { Button, Card } from './ui'
import { cn } from './lib/utils'

/** Green done / amber in progress / grey not started. */
export function TopicIcon({ status, className }: { status: TopicRow['status']; className?: string }) {
  if (status === 'Covered') return <CircleCheck aria-label="Covered" className={cn('size-5 shrink-0 text-success-soft-foreground', className)} />
  if (status === 'Partial') return <CircleDot aria-label="Partly covered" className={cn('size-5 shrink-0 text-warning-soft-foreground', className)} />
  return <CircleDashed aria-label="Not started" className={cn('size-5 shrink-0 text-muted-foreground/60', className)} />
}

/** Covered (solid) and partly covered (lighter) as one bar. */
export function TopicProgressBar({ covered, partial = 0, total, className }: { covered: number; partial?: number; total: number; className?: string }) {
  const pc = total ? (covered / total) * 100 : 0
  const pp = total ? (partial / total) * 100 : 0
  return (
    <div className={cn('flex h-2 overflow-hidden rounded-full bg-muted', className)} role="progressbar"
      aria-valuenow={Math.round(pc)} aria-valuemin={0} aria-valuemax={100} aria-label={`${covered} of ${total} topics covered`}>
      <div className="h-full bg-emerald-500 transition-[width] duration-700" style={{ width: `${pc}%` }} />
      <div className="h-full bg-amber-400/70 transition-[width] duration-700" style={{ width: `${pp}%` }} />
    </div>
  )
}

export function TopicList({ topics, currentWeek, slug }: { topics: TopicRow[]; currentWeek?: number; slug?: string }) {
  return (
    <ol className="divide-y">
      {topics.map(t => {
        const behind = currentWeek !== undefined && t.plannedWeek !== null && t.plannedWeek <= currentWeek && t.status !== 'Covered'
        return (
          <li key={t.id} className="flex items-start gap-3 py-2.5">
            <TopicIcon status={t.status} className="mt-0.5" />
            <div className="min-w-0 flex-1">
              <p className={cn('text-sm font-medium', t.status === 'Covered' && 'text-muted-foreground')}>{t.title}</p>
              {t.details && <p className="text-xs text-muted-foreground">{t.details}</p>}
              {slug && !!t.resources?.length && (
                <div className="mt-1.5 flex flex-wrap gap-1.5">{t.resources.map(a => <AttachmentLink key={a.id} slug={slug} a={a} />)}</div>
              )}
            </div>
            {t.plannedWeek !== null && (
              <span className={cn('shrink-0 rounded-full px-2 py-0.5 text-[11px] font-semibold',
                behind ? 'bg-warning-soft text-warning-soft-foreground' : 'bg-muted text-muted-foreground')}>
                Week {t.plannedWeek}
              </span>
            )}
          </li>
        )
      })}
    </ol>
  )
}

export function AttachmentLink({ slug, a, onRemove }: { slug: string; a: { id: string; fileName: string; sizeBytes: number }; onRemove?: () => void }) {
  return (
    <span className="inline-flex max-w-full items-center gap-1 rounded-lg border bg-card text-sm">
      <a href={fileUrl(slug, a.id)} target="_blank" rel="noopener" className="inline-flex min-w-0 items-center gap-1.5 px-2.5 py-1.5 font-medium hover:text-primary">
        <FileText className="size-4 shrink-0 text-danger-soft-foreground" />
        <span className="truncate">{a.fileName}</span>
        <span className="shrink-0 text-xs text-muted-foreground">{fileSize(a.sizeBytes)}</span>
      </a>
      <a href={fileUrl(slug, a.id, true)} className="px-1.5 text-muted-foreground hover:text-foreground" aria-label={`Download ${a.fileName}`} title="Download">
        <Download className="size-4" />
      </a>
      {onRemove && (
        <button type="button" onClick={onRemove} className="pr-2 text-muted-foreground hover:text-danger-soft-foreground" aria-label={`Remove ${a.fileName}`} title="Remove">
          <X className="size-4" />
        </button>
      )}
    </span>
  )
}

export function HomeworkCard({ h, slug, onEdit, onDelete, children }: {
  h: HomeworkItem; slug: string; onEdit?: () => void; onDelete?: () => void; children?: React.ReactNode
}) {
  const overdue = h.dueDate !== null && new Date(`${h.dueDate}T23:59:59`) < new Date()
  return (
    <Card className="animate-rise p-4">
      <div className="flex items-start gap-3">
        <div className="min-w-0 flex-1">
          <p className="font-semibold leading-snug">{h.title}</p>
          <p className="mt-0.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
            <span>Set {fmtDateTime(h.createdAt)}</span>
            {h.dueDate && (
              <span className={cn('inline-flex items-center gap-1 font-semibold', overdue ? 'text-muted-foreground' : 'text-primary-soft-foreground')}>
                <CalendarClock className="size-3.5" />Due {fmtDate(h.dueDate)}
              </span>
            )}
          </p>
        </div>
        {onEdit && <Button size="sm" variant="ghost" onClick={onEdit} aria-label={`Edit ${h.title}`}><Pencil /></Button>}
        {onDelete && <Button size="sm" variant="ghost" onClick={onDelete} aria-label={`Delete ${h.title}`} className="hover:text-danger-soft-foreground"><Trash2 /></Button>}
      </div>
      {h.instructions && <p className="mt-2 whitespace-pre-wrap text-sm leading-relaxed">{h.instructions}</p>}
      {h.attachments.length > 0 && (
        <div className="mt-3 flex flex-wrap gap-2">{h.attachments.map(a => <AttachmentLink key={a.id} slug={slug} a={a} />)}</div>
      )}
      {children}
    </Card>
  )
}

export const progressMeta: Record<ProgressFlag, { label: string; icon: typeof ThumbsUp; cls: string }> = {
  OnTrack: { label: 'On track', icon: ThumbsUp, cls: 'bg-primary-soft text-primary-soft-foreground' },
  NeedsAttention: { label: 'Needs attention', icon: TriangleAlert, cls: 'bg-warning-soft text-warning-soft-foreground' },
  Excelling: { label: 'Excelling', icon: Sparkles, cls: 'bg-success-soft text-success-soft-foreground' },
}

export function ProgressBadge({ flag, className }: { flag: ProgressFlag; className?: string }) {
  const m = progressMeta[flag]
  return <span className={cn('inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold', m.cls, className)}><m.icon className="size-3.5" />{m.label}</span>
}

export const homeworkStatusMeta: Record<HomeworkStatus, { label: string; short: string; cls: string }> = {
  Done: { label: 'Handed in', short: '✓', cls: 'bg-success-soft text-success-soft-foreground' },
  Late: { label: 'Handed in late', short: 'L', cls: 'bg-warning-soft text-warning-soft-foreground' },
  Missing: { label: 'Not handed in', short: '✗', cls: 'bg-danger-soft text-danger-soft-foreground' },
}

export function HomeworkStatusBadge({ status }: { status: HomeworkStatus }) {
  const m = homeworkStatusMeta[status]
  return <span className={cn('inline-flex items-center rounded-full px-2.5 py-0.5 text-xs font-semibold', m.cls)}>{m.label}</span>
}
