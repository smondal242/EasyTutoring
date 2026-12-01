import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Archive, ArchiveRestore, DoorOpen, MapPin, Pencil, Plus, Trash2, Users } from 'lucide-react'
import { api, type Room, type Venue } from '../api'
import { tq, useSlug } from '../hooks'
import { Badge, Button, Card, Empty, ErrorBox, Field, Loading, PageTitle, inputCls, useConfirm, useToast } from '../ui'
import { cn } from '../lib/utils'

export const useVenues = (slug: string) =>
  useQuery({ queryKey: tq(slug, 'venues'), queryFn: () => api<Venue[]>(`/centre/${slug}/venues`) })

/** Owner only: where the centre teaches. Classes pick a room from here, so locations read the same everywhere. */
export default function Venues() {
  const slug = useSlug()
  const q = useVenues(slug)
  const [adding, setAdding] = useState(false)
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const venues = q.data!

  return (
    <div className="space-y-5">
      <PageTitle sub="Add the places you teach and their rooms. When you set up a class you pick a room, and two classes cannot share a room at the same time."
        action={!adding && <Button onClick={() => setAdding(true)}><Plus />Add venue</Button>}>
        Venues
      </PageTitle>
      {adding && <VenueForm slug={slug} onDone={() => setAdding(false)} />}
      {venues.length === 0 && !adding && (
        <Empty title="No venues yet" hint="Add your first venue, then the rooms in it." icon={MapPin}
          action={<Button onClick={() => setAdding(true)}><Plus />Add venue</Button>} />
      )}
      {venues.map(v => <VenueCard key={v.id} v={v} slug={slug} />)}
    </div>
  )
}

function useRefresh(slug: string) {
  const qc = useQueryClient()
  return () => qc.invalidateQueries({ queryKey: ['t', slug] })
}

function VenueForm({ slug, existing, onDone }: { slug: string; existing?: Venue; onDone: () => void }) {
  const toast = useToast()
  const refresh = useRefresh(slug)
  const [name, setName] = useState(existing?.name ?? '')
  const [address, setAddress] = useState(existing?.address ?? '')
  const save = useMutation({
    mutationFn: () => {
      const body = { name, address: address || null, archived: existing?.archived ?? false }
      return existing
        ? api<{ message: string }>(`/centre/${slug}/venues/${existing.id}`, { method: 'PUT', body })
        : api<{ message: string }>(`/centre/${slug}/venues`, { method: 'POST', body })
    },
    onSuccess: r => { toast(r?.message ?? 'Saved.'); refresh(); onDone() },
  })
  return (
    <Card className="animate-rise p-5">
      <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate() }} className="space-y-4">
        <h2 className="font-semibold">{existing ? 'Edit venue' : 'Add a venue'}</h2>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Name"><input className={inputCls} required maxLength={100} value={name} onChange={e => setName(e.target.value)} placeholder="Chatswood centre" autoFocus /></Field>
          <Field label="Address (optional)" hint="Families see this on the class"><input className={inputCls} maxLength={300} value={address} onChange={e => setAddress(e.target.value)} placeholder="Shop 4, 12 Victoria Ave, Chatswood" /></Field>
        </div>
        {save.error && <ErrorBox error={save.error} />}
        <div className="flex gap-2">
          <Button type="submit" loading={save.isPending}>{existing ? 'Save' : 'Add venue'}</Button>
          <Button type="button" variant="ghost" onClick={onDone}>Cancel</Button>
        </div>
      </form>
    </Card>
  )
}

function VenueCard({ v, slug }: { v: Venue; slug: string }) {
  const toast = useToast()
  const confirm = useConfirm()
  const refresh = useRefresh(slug)
  const [editing, setEditing] = useState(false)
  const [addingRoom, setAddingRoom] = useState(v.rooms.length === 0 && !v.archived)
  const inUse = v.rooms.some(r => r.usedBy.length > 0)

  const setArchived = useMutation({
    mutationFn: (archived: boolean) => api<{ message: string }>(`/centre/${slug}/venues/${v.id}`, { method: 'PUT', body: { name: v.name, address: v.address, archived } }),
    onSuccess: (_, archived) => { toast(archived ? 'Venue archived. Existing classes keep it.' : 'Venue restored.'); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not change the venue', 'error'),
  })
  const remove = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/venues/${v.id}/delete`, { method: 'POST', body: {} }),
    onSuccess: r => { toast(r.message); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete the venue', 'error'),
  })

  if (editing) return <VenueForm slug={slug} existing={v} onDone={() => setEditing(false)} />
  return (
    <Card className={cn('animate-rise p-5', v.archived && 'opacity-80')}>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 className="flex flex-wrap items-center gap-2 text-lg font-bold tracking-tight">{v.name}{v.archived && <Badge>Archived</Badge>}</h2>
          <p className="mt-0.5 flex items-center gap-1.5 text-sm text-muted-foreground"><MapPin className="size-4 shrink-0" />{v.address || 'No address yet'}</p>
        </div>
        <div className="flex items-center gap-1">
          <Button size="sm" variant="ghost" aria-label={`Edit ${v.name}`} onClick={() => setEditing(true)}><Pencil /></Button>
          <Button size="sm" variant="ghost" loading={setArchived.isPending} aria-label={v.archived ? `Restore ${v.name}` : `Archive ${v.name}`}
            onClick={() => setArchived.mutate(!v.archived)}>{v.archived ? <ArchiveRestore /> : <Archive />}</Button>
          <Button size="sm" variant="ghost" className="hover:text-danger-soft-foreground" aria-label={`Delete ${v.name}`} loading={remove.isPending}
            onClick={async () => {
              if (await confirm({
                title: `Delete ${v.name}?`,
                description: inUse ? 'Classes are using its rooms, so it cannot be deleted. Archive it instead to stop new classes using it.'
                  : `${v.rooms.length ? `Its ${v.rooms.length} room${v.rooms.length === 1 ? '' : 's'} will be deleted too. ` : ''}This cannot be undone.`,
                confirmText: 'Delete venue', destructive: true,
              })) remove.mutate()
            }}><Trash2 /></Button>
        </div>
      </div>

      <ul className="mt-4 divide-y">
        {v.rooms.map(r => <RoomRow key={r.id} r={r} slug={slug} />)}
      </ul>
      {v.rooms.length === 0 && !addingRoom && <p className="mt-3 text-sm text-muted-foreground">No rooms yet.</p>}
      {addingRoom
        ? <RoomForm slug={slug} venueId={v.id} onDone={() => setAddingRoom(false)} />
        : <Button size="sm" variant="soft" className="mt-3" onClick={() => setAddingRoom(true)}><Plus />Add a room</Button>}
    </Card>
  )
}

function RoomRow({ r, slug }: { r: Room; slug: string }) {
  const toast = useToast()
  const confirm = useConfirm()
  const refresh = useRefresh(slug)
  const [editing, setEditing] = useState(false)
  const setArchived = useMutation({
    mutationFn: (archived: boolean) => api(`/centre/${slug}/rooms/${r.id}`, { method: 'PUT', body: { name: r.name, capacity: r.capacity, archived } }),
    onSuccess: (_, archived) => { toast(archived ? 'Room archived. Existing classes keep it.' : 'Room restored.'); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not change the room', 'error'),
  })
  const remove = useMutation({
    mutationFn: () => api<{ message: string }>(`/centre/${slug}/rooms/${r.id}/delete`, { method: 'POST', body: {} }),
    onSuccess: res => { toast(res.message); refresh() },
    onError: e => toast(e instanceof Error ? e.message : 'Could not delete the room', 'error'),
  })
  if (editing) return <li className="py-3"><RoomForm slug={slug} existing={r} onDone={() => setEditing(false)} /></li>
  return (
    <li className="flex flex-wrap items-center gap-x-3 gap-y-1 py-3">
      <span className={cn('grid size-9 shrink-0 place-items-center rounded-full bg-primary-soft text-primary-soft-foreground', r.archived && 'bg-muted text-muted-foreground')}><DoorOpen className="size-4" /></span>
      <div className="min-w-0 flex-1">
        <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
          {r.name}
          {r.capacity && <span className="inline-flex items-center gap-1 text-xs font-normal text-muted-foreground"><Users className="size-3.5" />fits {r.capacity}</span>}
          {r.archived && <Badge>Archived</Badge>}
        </p>
        <p className="text-xs text-muted-foreground">{r.usedBy.length ? `Used by ${r.usedBy.join(', ')}` : 'Not used by any class'}</p>
      </div>
      <div className="flex items-center">
        <Button size="sm" variant="ghost" aria-label={`Edit ${r.name}`} onClick={() => setEditing(true)}><Pencil /></Button>
        <Button size="sm" variant="ghost" loading={setArchived.isPending} aria-label={r.archived ? `Restore ${r.name}` : `Archive ${r.name}`}
          onClick={() => setArchived.mutate(!r.archived)}>{r.archived ? <ArchiveRestore /> : <Archive />}</Button>
        <Button size="sm" variant="ghost" className="hover:text-danger-soft-foreground" aria-label={`Delete ${r.name}`} loading={remove.isPending}
          onClick={async () => {
            if (await confirm({
              title: `Delete ${r.name}?`,
              description: r.usedBy.length ? 'Classes are using this room, so it cannot be deleted. Archive it instead.' : 'This cannot be undone.',
              confirmText: 'Delete room', destructive: true,
            })) remove.mutate()
          }}><Trash2 /></Button>
      </div>
    </li>
  )
}

function RoomForm({ slug, venueId, existing, onDone }: { slug: string; venueId?: string; existing?: Room; onDone: () => void }) {
  const toast = useToast()
  const refresh = useRefresh(slug)
  const [name, setName] = useState(existing?.name ?? '')
  const [capacity, setCapacity] = useState(existing?.capacity?.toString() ?? '')
  const save = useMutation({
    mutationFn: () => {
      const body = { name, capacity: capacity ? Number(capacity) : null, archived: existing?.archived ?? false }
      return existing
        ? api<{ message: string }>(`/centre/${slug}/rooms/${existing.id}`, { method: 'PUT', body })
        : api<{ message: string }>(`/centre/${slug}/venues/${venueId}/rooms`, { method: 'POST', body })
    },
    onSuccess: r => { toast(r?.message ?? 'Saved.'); refresh(); onDone() },
  })
  return (
    <form onSubmit={(e: FormEvent) => { e.preventDefault(); save.mutate() }} className="mt-3 space-y-3 rounded-xl bg-muted/50 p-3">
      <div className="grid gap-3 sm:grid-cols-[1fr_9rem]">
        <Field label="Room name"><input className={inputCls} required maxLength={100} value={name} onChange={e => setName(e.target.value)} placeholder="Room 1" autoFocus /></Field>
        <Field label="Fits (optional)"><input className={inputCls} type="number" inputMode="numeric" min={1} max={500} value={capacity} onChange={e => setCapacity(e.target.value)} placeholder="8" /></Field>
      </div>
      {save.error && <ErrorBox error={save.error} />}
      <div className="flex gap-2">
        <Button type="submit" size="sm" loading={save.isPending}>{existing ? 'Save' : 'Add room'}</Button>
        <Button type="button" size="sm" variant="ghost" onClick={onDone}>Cancel</Button>
      </div>
    </form>
  )
}
