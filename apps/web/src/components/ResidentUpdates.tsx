import { useEffect } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, BellOff, CheckCircle2, MessageSquareText, RefreshCw } from 'lucide-react'
import { api } from '../lib/api'
import type { NotificationFeed } from '../lib/types'
import { relativeTime } from '../lib/format'

/** The signed-in resident's in-app updates, refreshed every minute. */
export function useResidentFeed(enabled = true) {
  return useQuery({ queryKey: ['public-notifications'], queryFn: () => api<NotificationFeed>('/api/public/notifications'), refetchInterval: 60_000, enabled })
}

const icons: Record<string, typeof CheckCircle2> = { success: CheckCircle2, warning: AlertTriangle, comment: MessageSquareText, status: RefreshCw }
const complaintOf = (link: string) => new URLSearchParams(link.split('?')[1] ?? '').get('complaint')

/** Full list of updates. Viewing it marks them read. */
export function ResidentUpdates({ onOpenComplaint }: { onOpenComplaint: (number: string) => void }) {
  const feed = useResidentFeed()
  const queryClient = useQueryClient()
  const readAll = useMutation({ mutationFn: () => api<void>('/api/public/notifications/read-all', { method: 'POST' }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['public-notifications'] }) })
  const unread = feed.data?.unreadCount ?? 0
  useEffect(() => {
    if (!unread) return
    const timer = window.setTimeout(() => readAll.mutate(), 1500)
    return () => window.clearTimeout(timer)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [unread])

  if (feed.isLoading) return <div className="rp-empty"><p>Loading your updates…</p></div>
  if (feed.isError) return <div className="rp-empty"><p>Updates could not be loaded. Check your connection and try again.</p><button className="button button-ghost" onClick={() => feed.refetch()}>Try again</button></div>
  if (!feed.data?.items.length) return <div className="rp-empty"><BellOff /><h3>No updates yet</h3><p>When your complaint is approved, assigned, answered or completed, you’ll see it here.</p></div>
  return <ul className="ru">
    {feed.data.items.map(item => {
      const Icon = icons[item.type] ?? RefreshCw
      const number = complaintOf(item.link)
      const body = <>
        <span className={`ru-icon ru-${item.type}`}><Icon size={17} /></span>
        <span className="ru-text">
          <span className="ru-head"><strong>{item.title}</strong><time dateTime={item.createdAt}>{relativeTime(item.createdAt)}</time></span>
          <span className="ru-msg">{item.message}</span>
          {number && <span className="ru-link">Open {number}</span>}
        </span>
        {!item.isRead && <i className="ru-dot" aria-label="New" />}
      </>
      return <li key={item.id} className={item.isRead ? '' : 'unread'}>
        {number ? <button type="button" onClick={() => onOpenComplaint(number)}>{body}</button> : <div>{body}</div>}
      </li>
    })}
  </ul>
}
