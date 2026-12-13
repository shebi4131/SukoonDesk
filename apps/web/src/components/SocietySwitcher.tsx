import { useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useMutation, useQuery } from '@tanstack/react-query'
import { Building2, Check, ChevronDown, LayoutGrid } from 'lucide-react'
import { useAuth } from '../auth/auth-context'
import { api, ApiError } from '../lib/api'
import type { CurrentUser } from '../lib/types'
import { useDismiss } from '../lib/useDismiss'

type TenantOption = { id: string; name: string; slug: string; isActive: boolean }

/** Sidebar header. A platform administrator can open any active society from here and come back to the console. */
export function SocietySwitcher() {
  const { user, completeSignIn } = useAuth()
  const [open, setOpen] = useState(false)
  const [error, setError] = useState('')
  const ref = useRef<HTMLDivElement>(null)
  useDismiss(ref, open, () => setOpen(false))
  const navigate = useNavigate()
  const canSwitch = !!user?.isPlatformAdmin
  const tenants = useQuery({
    queryKey: ['platform', 'switcher'],
    queryFn: () => api<{ tenants: TenantOption[] }>('/api/platform/dashboard'),
    enabled: canSwitch && open,
  })
  const go = useMutation({
    mutationFn: (target: string | null) => api<CurrentUser>(target ? `/api/platform/tenants/${target}/open` : '/api/platform/return', { method: 'POST' }),
    onSuccess: (next) => {
      setOpen(false); setError('')
      completeSignIn(next) // drops the previous workspace's cached data and keeps the new sign-in
      navigate(next.isPlatformWorkspace ? '/app/platform' : '/app', { replace: true })
    },
    onError: e => setError(e instanceof ApiError ? e.message : 'The society could not be opened.'),
  })
  if (!user) return null

  const face = <>
    <span className="society-avatar">{user.isPlatformWorkspace ? <LayoutGrid size={17} /> : user.tenant.name.charAt(0)}</span>
    <span><small>{user.isPlatformWorkspace ? 'Platform console' : 'Current society'}</small><strong>{user.isPlatformWorkspace ? 'All societies' : user.tenant.name}</strong></span>
  </>
  if (!canSwitch) return <div className="society-switcher">{face}</div>

  return <div className="society-switcher-wrap" ref={ref}>
    <button type="button" className="society-switcher" aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(v => !v)}>{face}<ChevronDown size={16} /></button>
    {open && <div className="society-menu" role="menu">
      <button type="button" role="menuitem" className={user.isPlatformWorkspace ? 'on' : ''} disabled={go.isPending} onClick={() => user.isPlatformWorkspace ? setOpen(false) : go.mutate(null)}>
        <LayoutGrid size={16} /><span>Platform console</span>{user.isPlatformWorkspace && <Check size={15} />}
      </button>
      <p>Open a society</p>
      {tenants.isLoading && <small className="society-menu-note">Loading societies…</small>}
      {tenants.data && !tenants.data.tenants.length && <small className="society-menu-note">No societies yet.</small>}
      {tenants.data?.tenants.map(t => {
        const current = !user.isPlatformWorkspace && user.tenant.tenantId === t.id
        return <button type="button" role="menuitem" key={t.id} className={current ? 'on' : ''} disabled={!t.isActive || go.isPending}
          title={t.isActive ? undefined : 'Activate this society first'} onClick={() => current ? setOpen(false) : go.mutate(t.id)}>
          <Building2 size={16} /><span>{t.name}<small>{t.isActive ? t.slug : 'Suspended'}</small></span>{current && <Check size={15} />}
        </button>
      })}
      {error && <small className="society-menu-note error" role="alert">{error}</small>}
    </div>}
  </div>
}
