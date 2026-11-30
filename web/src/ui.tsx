import { createContext, useCallback, useContext, useRef, useState, type ButtonHTMLAttributes, type ComponentType, type ReactNode } from 'react'
import { Slot } from '@radix-ui/react-slot'
import * as AlertDialog from '@radix-ui/react-alert-dialog'
import { cva, type VariantProps } from 'class-variance-authority'
import { Toaster, toast as sonner } from 'sonner'
import { AlertTriangle, Inbox, Loader2 } from 'lucide-react'
import { cn, hueOf, initials } from './lib/utils'
import { useTheme } from './theme'

// ============ Toasts (sonner): instant confirmation for every action ============
const ToastCtx = createContext<(text: string, kind?: 'ok' | 'error') => void>(() => {})
export const useToast = () => useContext(ToastCtx)

// ============ Confirm dialog (replaces window.confirm) ============
type ConfirmOpts = { title: string; description?: string; confirmText?: string; destructive?: boolean }
const ConfirmCtx = createContext<(o: ConfirmOpts) => Promise<boolean>>(async () => false)
export const useConfirm = () => useContext(ConfirmCtx)

export function UiProvider({ children }: { children: ReactNode }) {
  const { resolved } = useTheme()
  const push = useCallback((text: string, kind: 'ok' | 'error' = 'ok') => {
    if (kind === 'error') sonner.error(text, { duration: 6000 })
    else sonner.success(text, { duration: 4500 })
  }, [])

  const [opts, setOpts] = useState<ConfirmOpts | null>(null)
  const resolver = useRef<(v: boolean) => void>(() => {})
  const confirm = useCallback((o: ConfirmOpts) => new Promise<boolean>(res => { resolver.current = res; setOpts(o) }), [])
  const close = (v: boolean) => { resolver.current(v); setOpts(null) }

  return (
    <ToastCtx.Provider value={push}>
      <ConfirmCtx.Provider value={confirm}>
        {children}
        <Toaster position="top-center" theme={resolved} richColors closeButton offset={{ top: 'calc(env(safe-area-inset-top) + 12px)' }}
          toastOptions={{ classNames: { toast: '!rounded-2xl !shadow-pop !font-sans' } }} />
        <AlertDialog.Root open={!!opts} onOpenChange={o => { if (!o) close(false) }}>
          <AlertDialog.Portal>
            <AlertDialog.Overlay className="animate-fade fixed inset-0 z-50 bg-black/50 backdrop-blur-sm" />
            <AlertDialog.Content className="animate-rise fixed left-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-sm -translate-x-1/2 -translate-y-1/2 rounded-2xl border bg-card p-5 shadow-pop">
              <div className="flex gap-3">
                <div className={cn('grid size-10 shrink-0 place-items-center rounded-full', opts?.destructive ? 'bg-danger-soft text-danger-soft-foreground' : 'bg-primary-soft text-primary-soft-foreground')}>
                  <AlertTriangle className="size-5" />
                </div>
                <div>
                  <AlertDialog.Title className="text-base font-semibold">{opts?.title}</AlertDialog.Title>
                  {opts?.description && <AlertDialog.Description className="mt-1 text-sm text-muted-foreground">{opts.description}</AlertDialog.Description>}
                </div>
              </div>
              <div className="mt-5 flex justify-end gap-2">
                <AlertDialog.Cancel asChild><Button variant="outline" onClick={() => close(false)}>Keep it</Button></AlertDialog.Cancel>
                <AlertDialog.Action asChild>
                  <Button variant={opts?.destructive ? 'destructive' : 'default'} onClick={() => close(true)}>{opts?.confirmText ?? 'Confirm'}</Button>
                </AlertDialog.Action>
              </div>
            </AlertDialog.Content>
          </AlertDialog.Portal>
        </AlertDialog.Root>
      </ConfirmCtx.Provider>
    </ToastCtx.Provider>
  )
}

// ============ Button ============
const buttonVariants = cva(
  'inline-flex shrink-0 items-center justify-center gap-2 whitespace-nowrap rounded-xl text-sm font-semibold transition-all outline-none disabled:pointer-events-none disabled:opacity-50 active:scale-[0.98] [&_svg]:size-4 [&_svg]:shrink-0',
  {
    variants: {
      variant: {
        default: 'bg-primary text-primary-foreground shadow-sm shadow-primary/30 hover:brightness-110',
        soft: 'bg-primary-soft text-primary-soft-foreground hover:brightness-95 dark:hover:brightness-110',
        outline: 'border bg-card text-foreground hover:bg-muted',
        ghost: 'text-muted-foreground hover:bg-muted hover:text-foreground',
        destructive: 'bg-danger-soft text-danger-soft-foreground hover:brightness-95 dark:hover:brightness-110',
      },
      size: { sm: 'h-9 px-3', md: 'h-11 px-4', lg: 'h-12 px-6 text-base', icon: 'size-10' },
    },
    defaultVariants: { variant: 'default', size: 'md' },
  },
)

export function Button({ className, variant, size, asChild, loading, children, disabled, ...props }:
  ButtonHTMLAttributes<HTMLButtonElement> & VariantProps<typeof buttonVariants> & { asChild?: boolean; loading?: boolean }) {
  const Comp = asChild ? Slot : 'button'
  return (
    <Comp className={cn(buttonVariants({ variant, size }), className)} disabled={disabled || loading} {...props}>
      {asChild ? children : <>{loading && <Loader2 className="animate-spin" />}{children}</>}
    </Comp>
  )
}

// ============ Surfaces & text ============
export function Card({ children, className, ...rest }: { children: ReactNode; className?: string } & React.HTMLAttributes<HTMLElement>) {
  return <section {...rest} className={cn('rounded-2xl border bg-card text-card-foreground shadow-card', className)}>{children}</section>
}

const badgeTones = {
  neutral: 'bg-muted text-muted-foreground',
  primary: 'bg-primary-soft text-primary-soft-foreground',
  success: 'bg-success-soft text-success-soft-foreground',
  warning: 'bg-warning-soft text-warning-soft-foreground',
  danger: 'bg-danger-soft text-danger-soft-foreground',
}
export function Badge({ children, tone = 'neutral', className }: { children: ReactNode; tone?: keyof typeof badgeTones; className?: string }) {
  return <span className={cn('inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold', badgeTones[tone], className)}>{children}</span>
}

export function PageTitle({ children, sub, action }: { children: ReactNode; sub?: ReactNode; action?: ReactNode }) {
  return (
    <header className="animate-rise mb-6 flex items-end justify-between gap-4">
      <div>
        <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">{children}</h1>
        {sub && <p className="mt-1 text-sm text-muted-foreground sm:text-base">{sub}</p>}
      </div>
      {action}
    </header>
  )
}

export function Empty({ title, hint, icon: Icon = Inbox, action }: { title: string; hint?: string; icon?: ComponentType<{ className?: string }>; action?: ReactNode }) {
  return (
    <div className="animate-rise flex flex-col items-center rounded-2xl border border-dashed p-10 text-center">
      <div className="mb-3 grid size-12 place-items-center rounded-full bg-primary-soft text-primary-soft-foreground"><Icon className="size-6" /></div>
      <p className="font-semibold">{title}</p>
      {hint && <p className="mt-1 max-w-xs text-sm text-muted-foreground">{hint}</p>}
      {action && <div className="mt-4">{action}</div>}
    </div>
  )
}

export function ErrorBox({ error }: { error: unknown }) {
  return (
    <div className="flex items-start gap-3 rounded-2xl bg-danger-soft p-4 text-sm text-danger-soft-foreground" role="alert">
      <AlertTriangle className="mt-0.5 size-4 shrink-0" />
      {error instanceof Error ? error.message : 'Something went wrong.'}
    </div>
  )
}

// ============ Form controls ============
export function Field({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <label className="block">
      <span className="mb-1.5 block text-sm font-medium">{label}</span>
      {children}
      {hint && <span className="mt-1 block text-xs text-muted-foreground">{hint}</span>}
    </label>
  )
}

export const inputCls =
  'block w-full h-11 rounded-xl border bg-card px-3.5 text-base text-foreground shadow-xs transition placeholder:text-muted-foreground/70 focus:border-ring focus:outline-none focus:ring-4 focus:ring-ring/15 sm:text-sm'
export const textareaCls = cn(inputCls, 'h-auto min-h-24 py-2.5 leading-relaxed')

// ============ Visual atoms ============
export function Avatar({ name, size = 40, className }: { name: string; size?: number; className?: string }) {
  const h = hueOf(name)
  return (
    <span aria-hidden className={cn('inline-grid shrink-0 place-items-center rounded-full font-semibold text-white', className)}
      style={{ width: size, height: size, fontSize: size * 0.38,
        background: `linear-gradient(135deg, oklch(0.68 0.16 ${h}), oklch(0.52 0.2 ${(h + 40) % 360}))` }}>
      {initials(name)}
    </span>
  )
}

/** Capacity bar: calm when there is room, amber when nearly full, red when full. */
export function CapacityBar({ filled, capacity, className }: { filled: number; capacity: number; className?: string }) {
  const pct = capacity === 0 ? 0 : Math.min(100, Math.round((filled / capacity) * 100))
  const color = pct >= 100 ? 'bg-danger' : pct >= 75 ? 'bg-amber-500' : 'bg-primary'
  return (
    <div className={cn('h-2 overflow-hidden rounded-full bg-muted', className)} role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}>
      <div className={cn('h-full rounded-full transition-[width] duration-700', color)} style={{ width: `${pct}%` }} />
    </div>
  )
}

export function StatTile({ icon: Icon, label, value, sub, tone = 'primary', children }: {
  icon: ComponentType<{ className?: string }>; label: string; value: string; sub?: string; tone?: 'primary' | 'success' | 'warning'; children?: ReactNode
}) {
  const tones = { primary: 'bg-primary-soft text-primary-soft-foreground', success: 'bg-success-soft text-success-soft-foreground', warning: 'bg-warning-soft text-warning-soft-foreground' }
  return (
    <Card className="animate-rise p-4">
      <div className="flex items-center justify-between">
        <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">{label}</p>
        <span className={cn('grid size-8 place-items-center rounded-lg', tones[tone])}><Icon className="size-4" /></span>
      </div>
      <p className="tabular mt-2 text-3xl font-bold tracking-tight">{value}</p>
      {sub && <p className="mt-0.5 text-xs text-muted-foreground">{sub}</p>}
      {children}
    </Card>
  )
}

export function Skeleton({ className }: { className?: string }) {
  return <div className={cn('relative overflow-hidden rounded-xl bg-muted', 'after:absolute after:inset-0 after:-translate-x-full after:animate-[shimmer_1.6s_infinite] after:bg-gradient-to-r after:from-transparent after:via-white/30 after:to-transparent dark:after:via-white/10', className)} />
}

export function Loading() {
  return (
    <div className="space-y-4" aria-busy="true" aria-label="Loading">
      <Skeleton className="h-9 w-48" />
      <Skeleton className="h-4 w-72" />
      <div className="grid gap-4 pt-2 sm:grid-cols-2">
        <Skeleton className="h-40" /><Skeleton className="h-40" /><Skeleton className="h-40" /><Skeleton className="h-40" />
      </div>
    </div>
  )
}
