# Frontend and design system

`web/` is a React 19 + TypeScript + Vite 7 single-page app, installable as a PWA.

## Run and build
```bash
cd web
npm ci            # exact versions from package-lock.json
npm run dev       # http://localhost:5173, proxies /api to http://localhost:5080 (override with API_URL)
npm run build     # type-check + production build into web/dist (the API image serves it)
```

## Stack
| Concern | Library |
|---|---|
| Build | Vite 7, `@vitejs/plugin-react` |
| Styling | Tailwind CSS 4 with semantic OKLCH design tokens (`web/src/index.css`) |
| Components | shadcn-style primitives on Radix (`alert-dialog`, `slot`), `class-variance-authority`, `clsx`, `tailwind-merge` |
| Icons / toasts / font | `lucide-react`, `sonner`, Inter variable (`@fontsource-variable/inter`, self-hosted) |
| Data | TanStack Query (cache, loading and error state) |
| Routing | `react-router-dom` 7 |
| PWA | `vite-plugin-pwa` (Workbox); API calls and the sign-in redirect are never cached |

## Structure
| File | Role |
|---|---|
| `src/main.tsx`, `src/App.tsx` | Providers and routes (`/login`, landing, `/c/:slug/...`) |
| `src/api.ts` | Typed fetch client (adds the CSRF header), API types, formatters (`money`, `fmtRange`, `to12h`, Sydney-time helpers) |
| `src/hooks.ts`, `src/actions.ts` | `useMe`, `useSlug`, query keys; `useAction` = mutation + toast + cache refresh |
| `src/ui.tsx` | Button (variants), Card, Badge, Avatar, CapacityBar, StatTile, Empty, Skeleton, confirm dialog (`useConfirm`), toasts |
| `src/theme.tsx` | Light/dark/system theme, stored in `localStorage` (`easytutoring.theme`); `index.html` sets it before first paint (no flash) |
| `src/pages/*` | Login, Landing, TenantLayout (sidebar on desktop, top bar + bottom tabs on phones), Home (owner dashboard / parent home), Classes, NewClass, Families, Notifications |

## Design tokens
Colours, radii and shadows are CSS variables in `src/index.css` (`--background`, `--primary`, `--muted`, `--success`, `--warning`, …) mapped into Tailwind through `@theme inline`.
Change the brand colour by editing `--primary` (light and dark blocks). Components use semantic classes (`bg-primary`, `text-muted-foreground`), never raw colours, so themes stay consistent.

## Conventions
- Mobile first: design at 375 px, then widen. Tap targets at least 40 px; the primary action is reachable by thumb (bottom tab bar, full-width buttons).
- Every action gives instant feedback: toast, plus a persistent alert from the server.
- Destructive actions ask first with the confirm dialog.
- Show times in Sydney time using the helpers in `api.ts`; never `toLocaleString` ad hoc.
- Keep pages small; split by route when bundles grow (code splitting is a planned improvement).

## Adding a screen
1. Add the page in `src/pages/`, register the route in `App.tsx`, add a nav item in `TenantLayout.tsx` if needed.
2. Fetch with `useQuery({ queryKey: tq(slug, 'thing'), queryFn: () => api<T>(...) })`; mutate with `useAction`.
3. Add types to `api.ts`. Check light and dark themes at phone and desktop widths.
