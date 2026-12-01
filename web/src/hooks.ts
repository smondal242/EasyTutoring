import { useQuery } from '@tanstack/react-query'
import { useParams } from 'react-router-dom'
import { api, ApiError, type Me } from './api'

export function useMe() {
  return useQuery({
    queryKey: ['me'],
    retry: false,
    staleTime: 60_000,
    queryFn: async () => {
      try {
        return await api<Me>('/me')
      } catch (e) {
        if (e instanceof ApiError && e.status === 401) return null // not signed in
        throw e
      }
    },
  })
}

/** The current centre. Today it comes from the URL path (localhost:5173/sunrise). When centres move to subdomains
 *  (sunrise.easytutoring.com.au) only this hook and `base()` change; every page already goes through them. */
export function useSlug() {
  return useParams().slug as string
}

/** Browser URL prefix for a centre's pages. (API calls still use /api/centre/{slug}/..., which is not user-visible.) */
export const base = (slug: string) => `/${slug}`
export const tq = (slug: string, ...rest: string[]) => ['t', slug, ...rest]
