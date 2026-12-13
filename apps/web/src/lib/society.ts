import { useQuery } from '@tanstack/react-query'
import { api } from './api'

export type SocietyConfig = { singleSocietySlug: string | null; societyName: string | null; complaintPolicy: string[]; complaintPolicyUrdu?: string[] }

const cacheKey = 'sukoondesk.societyConfig'

function cached(): SocietyConfig | undefined {
  try { const raw = window.sessionStorage.getItem(cacheKey); return raw ? JSON.parse(raw) as SocietyConfig : undefined } catch { return undefined }
}

/** Single-society branding and complaint policy. Falls back to SukoonDesk when no society is pinned. */
export function useSociety(tenantSlug?: string) {
  const query = useQuery({
    queryKey: ['society-config', tenantSlug ?? null],
    queryFn: async () => {
      const result = await api<SocietyConfig>(`/api/public/config${tenantSlug ? `?tenant=${encodeURIComponent(tenantSlug)}` : ''}`)
      if (!tenantSlug) window.sessionStorage.setItem(cacheKey, JSON.stringify(result))
      return result
    },
    initialData: tenantSlug ? undefined : cached(),
    staleTime: 5 * 60_000,
  })
  const data = query.data
  return {
    singleSocietySlug: data?.singleSocietySlug ?? null,
    isSingleSociety: !!data?.singleSocietySlug,
    name: data?.societyName ?? 'SukoonDesk',
    policy: data?.complaintPolicy ?? [],
    policyUrdu: data?.complaintPolicyUrdu ?? [],
    isLoading: query.isLoading,
  }
}

export function initials(name: string) {
  const words = name.replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter(Boolean)
  return (words.length === 1 ? words[0].slice(0, 2) : words.slice(0, 2).map(w => w[0]).join('')).toUpperCase()
}
