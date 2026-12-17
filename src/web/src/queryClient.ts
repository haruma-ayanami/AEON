import { QueryClient } from '@tanstack/vue-query'

// Only GET queries are cached. Financial mutations retain their existing request IDs.
export const queryClient = new QueryClient({
  defaultOptions: {
    queries: { retry: 1, staleTime: 0, gcTime: 0, refetchOnWindowFocus: false },
    mutations: { retry: false },
  },
})
