import { useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Bell } from 'lucide-react'
import { api } from '../lib/api'
import type { NotificationFeed } from '../lib/types'
import { relativeTime } from '../lib/format'
import { useDismiss } from '../lib/useDismiss'

/** In-app updates for a signed-in resident. Opening the menu marks them read. */
export function ResidentBell({ onOpenComplaint }: { onOpenComplaint: (number: string) => void }) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useDismiss(ref, open, () => setOpen(false))
  const queryClient = useQueryClient()
  const feed = useQuery({ queryKey: ['public-notifications'], queryFn: () => api<NotificationFeed>('/api/public/notifications'), refetchInterval: 60_000 })
  const readAll = useMutation({ mutationFn: () => api<void>('/api/public/notifications/read-all', { method: 'POST' }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['public-notifications'] }) })
  const toggle = () => { setOpen(v => !v); if (!open && feed.data?.unreadCount) readAll.mutate() }
  return <div className="notification-wrap" ref={ref}>
    <button type="button" className="icon-button notification-button" aria-label="Updates" aria-expanded={open} onClick={toggle}><Bell size={19} />{!!feed.data?.unreadCount && <span />}</button>
    {open && <div className="notification-menu"><header><div><strong>Updates</strong><small>About your complaints</small></div></header><div>
      {feed.data?.items.map(item => <button key={item.id} className={item.isRead ? '' : 'unread'} onClick={() => { setOpen(false); const number = new URLSearchParams(item.link.split('?')[1] ?? '').get('complaint'); if (number) onOpenComplaint(number) }}>
        <i className={`notification-type ${item.type}`} /><span><strong>{item.title}</strong><small>{item.message}</small><time>{relativeTime(item.createdAt)}</time></span>
      </button>)}
      {!feed.data?.items.length && <p>No updates yet.</p>}
    </div></div>}
  </div>
}
