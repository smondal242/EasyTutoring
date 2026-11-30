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

export function useSlug() {
  return useParams().slug as string
}

export const base = (slug: string) => `/c/${slug}`
export const tq = (slug: string, ...rest: string[]) => ['t', slug, ...rest]
