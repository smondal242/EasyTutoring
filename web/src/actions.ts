import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from './api'
import { useToast } from './ui'

/** Runs a POST, shows an instant confirmation (or the server's reason), and refreshes everything for the tenant. */
export function useAction(slug: string) {
  const qc = useQueryClient()
  const toast = useToast()
  return useMutation({
    mutationFn: ({ path, body }: { path: string; body?: unknown; success: string }) =>
      api(`/centre/${slug}${path}`, { method: 'POST', body: body ?? {} }),
    onSuccess: (_d, v) => {
      toast(v.success)
      qc.invalidateQueries({ queryKey: ['t', slug] })
    },
    onError: (e) => {
      toast(e instanceof Error ? e.message : 'Something went wrong.', 'error')
      qc.invalidateQueries({ queryKey: ['t', slug] }) // state may have changed (e.g. class just filled)
    },
  })
}
