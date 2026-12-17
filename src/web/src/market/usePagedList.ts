import { computed, nextTick, ref, watch } from 'vue'
import { useQuery } from '@tanstack/vue-query'
import { api, ApiError, me } from '../api'
import { t } from '../i18n'

const pageSize = 25

export function usePagedList<T>(path: () => string) {
  const limit = ref(pageSize)
  const extending = ref(false)
  const visibleLoading = ref(false)
  const endpoint = computed(path)
  watch(endpoint, () => {
    limit.value = pageSize
  }, { flush: 'sync' })

  const query = useQuery<T[], Error>({
    queryKey: computed(() => ['list', me.value?.userId, endpoint.value, limit.value]),
    enabled: computed(() => !!me.value),
    placeholderData: (previous, previousQuery) => {
      // Keep rows while loading another page, but never across users or filters.
      const sameUser = previousQuery?.queryKey[1] === me.value?.userId
      const sameEndpoint = previousQuery?.queryKey[2] === endpoint.value
      return sameUser && sameEndpoint ? previous : undefined
    },
    refetchInterval: 30000,
    queryFn: async ({ signal }) => {
      const rows: T[] = []
      const wanted = limit.value + 1
      const base = endpoint.value
      while (rows.length < wanted) {
        const count = Math.min(200, wanted - rows.length)
        const separator = base.includes('?') ? '&' : '?'
        const page = await api<T[]>(`${base}${separator}offset=${rows.length}&limit=${count}`, { signal })
        rows.push(...page)
        if (page.length < count) break
      }
      return rows
    },
  })
  const items = computed(() => me.value ? (query.data.value ?? []).slice(0, limit.value) as T[] : [])
  const more = computed(() => (query.data.value?.length ?? 0) > limit.value)
  const loading = computed(() => (query.isPending.value && !!me.value) || visibleLoading.value)
  const error = computed(() => {
    if (query.error.value instanceof ApiError) return query.error.value.message
    return query.error.value ? t('serverUnavailableCheckYourConnectionAndRetry') : ''
  })

  async function reload(silent = false, extend = false) {
    extending.value = extend
    visibleLoading.value = !silent
    try {
      if (extend) {
        limit.value += pageSize
        await nextTick()
      }
      await query.refetch({ cancelRefetch: false })
    } finally {
      extending.value = false
      visibleLoading.value = false
    }
  }

  return { items, loading, error, reload, more, extending, loadMore: () => reload(true, true) }
}
