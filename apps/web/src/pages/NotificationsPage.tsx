import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CheckCheck } from 'lucide-react'
import { useNavigate } from 'react-router-dom'
import { api } from '../lib/api'
import type { NotificationFeed } from '../lib/types'
import { dateTime, relativeTime } from '../lib/format'

const filters = [
  { key: 'all', label: 'All' }, { key: 'unread', label: 'Unread' },
  { key: 'approval', label: 'Approvals' }, { key: 'assignment', label: 'Assignments' }, { key: 'comment', label: 'Replies' },
] as const

export function NotificationsPage() {
  const [filter, setFilter] = useState<(typeof filters)[number]['key']>('all')
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const feed = useQuery({ queryKey: ['notifications', 'page'], queryFn: () => api<NotificationFeed>('/api/notifications/?limit=100') })
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['notifications'] })
  const markRead = useMutation({ mutationFn: (id: string) => api<void>(`/api/notifications/${id}/read`, { method: 'POST' }), onSuccess: refresh })
  const readAll = useMutation({ mutationFn: () => api<void>('/api/notifications/read-all', { method: 'POST' }), onSuccess: refresh })
  const items = (feed.data?.items ?? []).filter(n => filter === 'all' ? true : filter === 'unread' ? !n.isRead : n.type === filter)

  return <>
    <div className="page-heading"><div><p className="breadcrumb">Workspace / Notifications</p><h1>Notifications</h1><p>{feed.data?.unreadCount ?? 0} unread. The latest 100 are kept here.</p></div><button className="button button-ghost" disabled={!feed.data?.unreadCount || readAll.isPending} onClick={() => readAll.mutate()}><CheckCheck size={16} /> Mark all read</button></div>
    <div className="segmented-tabs" role="tablist">{filters.map(f => <button key={f.key} role="tab" aria-selected={filter === f.key} className={filter === f.key ? 'active' : ''} onClick={() => setFilter(f.key)}>{f.label}</button>)}</div>
    <section className="panel notification-page-list">
      {items.map(n => <button key={n.id} className={n.isRead ? '' : 'unread'} onClick={() => { if (!n.isRead) markRead.mutate(n.id); if (n.link) navigate(n.link) }}>
        <i className={`notification-type ${n.type}`} aria-hidden="true" />
        <span><strong>{n.title}</strong><small>{n.message}</small></span>
        <time dateTime={n.createdAt} title={dateTime(n.createdAt)}>{relativeTime(n.createdAt)}</time>
      </button>)}
      {!feed.isLoading && !items.length && <p className="notification-empty">{filter === 'unread' ? 'You have read everything.' : 'No notifications here yet.'}</p>}
    </section>
  </>
}
