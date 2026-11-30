import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { Monitor, Moon, Sun } from 'lucide-react'
import { cn } from './lib/utils'

type Theme = 'light' | 'dark' | 'system'
const Ctx = createContext<{ theme: Theme; resolved: 'light' | 'dark'; setTheme: (t: Theme) => void }>({
  theme: 'system', resolved: 'light', setTheme: () => {},
})
export const useTheme = () => useContext(Ctx)

const KEY = 'easytutoring.theme'
const read = (): Theme => {
  try { const v = localStorage.getItem(KEY); if (v === 'light' || v === 'dark' || v === 'system') return v } catch { /* storage blocked */ }
  return 'system'
}
const systemDark = () => window.matchMedia('(prefers-color-scheme: dark)').matches

export function ThemeProvider({ children }: { children: ReactNode }) {
  const [theme, setThemeState] = useState<Theme>(read)
  const [resolved, setResolved] = useState<'light' | 'dark'>(() => (read() === 'system' ? (systemDark() ? 'dark' : 'light') : (read() as 'light' | 'dark')))

  useEffect(() => {
    const apply = () => {
      const dark = theme === 'dark' || (theme === 'system' && systemDark())
      document.documentElement.classList.toggle('dark', dark)
      document.querySelector('meta[name="theme-color"]')?.setAttribute('content', dark ? '#14131f' : '#f7f7fb')
      setResolved(dark ? 'dark' : 'light')
    }
    apply()
    const mq = window.matchMedia('(prefers-color-scheme: dark)')
    mq.addEventListener('change', apply)
    return () => mq.removeEventListener('change', apply)
  }, [theme])

  const setTheme = (t: Theme) => {
    setThemeState(t)
    try { localStorage.setItem(KEY, t) } catch { /* ignore */ }
  }
  return <Ctx.Provider value={{ theme, resolved, setTheme }}>{children}</Ctx.Provider>
}

export function ThemeToggle({ className }: { className?: string }) {
  const { theme, setTheme } = useTheme()
  const options: { value: Theme; icon: typeof Sun; label: string }[] = [
    { value: 'light', icon: Sun, label: 'Light' },
    { value: 'system', icon: Monitor, label: 'System' },
    { value: 'dark', icon: Moon, label: 'Dark' },
  ]
  return (
    <div role="radiogroup" aria-label="Theme" className={cn('inline-flex rounded-full bg-muted p-1', className)}>
      {options.map(({ value, icon: Icon, label }) => (
        <button key={value} role="radio" aria-checked={theme === value} aria-label={label} title={label}
          onClick={() => setTheme(value)}
          className={cn('grid h-8 min-w-8 flex-1 place-items-center rounded-full text-muted-foreground transition',
            theme === value && 'bg-card text-foreground shadow-sm')}>
          <Icon className="size-4" />
        </button>
      ))}
    </div>
  )
}
