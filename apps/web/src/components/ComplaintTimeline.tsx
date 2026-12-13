import { Ban, CalendarCheck2, CheckCheck, CircleCheckBig, CircleDot, Clock3, Flag, Hourglass, Inbox, MessageCircleQuestion, RotateCcw, ShieldCheck, UserRoundCheck, Wrench } from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import { relativeTime, statusLabel } from '../lib/format'

const locale = () => document.documentElement.lang === 'ur-PK' ? 'ur-PK' : 'en-PK'
const day = (v: string) => new Intl.DateTimeFormat(locale(), { day: 'numeric', month: 'short', year: 'numeric' }).format(new Date(v))
const time = (v: string) => new Intl.DateTimeFormat(locale(), { hour: 'numeric', minute: '2-digit' }).format(new Date(v))

const look: Record<string, { icon: LucideIcon; tone: string }> = {
  Submitted: { icon: Inbox, tone: 'blue' }, Acknowledged: { icon: Inbox, tone: 'blue' },
  Approved: { icon: ShieldCheck, tone: 'teal' }, Assigned: { icon: UserRoundCheck, tone: 'violet' },
  InProgress: { icon: Wrench, tone: 'amber' }, WaitingOnResident: { icon: MessageCircleQuestion, tone: 'amber' },
  Reopened: { icon: RotateCcw, tone: 'red' }, Resolved: { icon: CircleCheckBig, tone: 'green' },
  Closed: { icon: CheckCheck, tone: 'green' }, Rejected: { icon: Ban, tone: 'red' }, Cancelled: { icon: Ban, tone: 'slate' },
}

export type TimelineEvent = { id?: string; toStatus: string; note: string; createdAt: string; actor?: string }

/** What happened to a complaint, newest first. */
export function ActivityTimeline({ events }: { events: TimelineEvent[] }) {
  const items = [...events].sort((a, b) => +new Date(b.createdAt) - +new Date(a.createdAt))
  if (!items.length) return <p className="muted-note">Nothing has happened yet.</p>
  return <ol className="tl">
    {items.map((e, i) => {
      const { icon: Icon, tone } = look[e.toStatus] ?? { icon: CircleDot, tone: 'slate' }
      return <li key={e.id ?? `${e.createdAt}-${i}`} className={`tl-item tone-${tone} ${i === 0 ? 'is-latest' : ''}`}>
        <span className="tl-icon"><Icon size={15} /></span>
        <div className="tl-body">
          <div className="tl-head"><strong>{statusLabel(e.toStatus)}</strong><time dateTime={e.createdAt} title={`${day(e.createdAt)}, ${time(e.createdAt)}`}>{relativeTime(e.createdAt)}</time></div>
          {e.note && <p>{e.note}</p>}
          <small>{e.actor ? `${e.actor} · ` : ''}{day(e.createdAt)}, {time(e.createdAt)}</small>
        </div>
      </li>
    })}
  </ol>
}

type DateRow = { label: string; value: string | null; icon: LucideIcon; by?: string | null; kind?: 'done' | 'target' | 'upcoming' }

/** The milestones of a complaint, in order. Dates still to come are shown as upcoming. */
export function KeyDates({ submittedAt, approvedAt, approvedBy, dueAt, resolvedAt, autoCloseAt, closedAt, open }: {
  submittedAt: string; approvedAt: string | null; approvedBy?: string | null; dueAt: string | null; resolvedAt: string | null; autoCloseAt: string | null; closedAt: string | null; open: boolean
}) {
  const overdue = open && !resolvedAt && dueAt && new Date(dueAt) < new Date()
  const rows: DateRow[] = [
    { label: 'Submitted', value: submittedAt, icon: Inbox, kind: 'done' },
    { label: 'Approved', value: approvedAt, icon: ShieldCheck, by: approvedBy, kind: 'done' },
    { label: overdue ? 'Target date (passed)' : 'Target date', value: dueAt, icon: Flag, kind: 'target' },
    { label: 'Completed', value: resolvedAt, icon: CircleCheckBig, kind: 'done' },
    { label: 'Closes automatically', value: closedAt ? null : autoCloseAt, icon: Hourglass, kind: 'upcoming' },
    { label: 'Closed', value: closedAt, icon: CalendarCheck2, kind: 'done' },
  ]
  return <ul className="kd">
    {rows.filter(r => r.value).map(r => <li key={r.label} className={`kd-row kd-${r.kind} ${r.kind === 'target' && overdue ? 'is-overdue' : ''}`}>
      <span className="kd-icon"><r.icon size={15} /></span>
      <div className="kd-label"><span>{r.label}</span>{r.by && <small>by {r.by}</small>}</div>
      <div className="kd-when"><strong>{day(r.value!)}</strong><small><Clock3 size={11} /> {time(r.value!)}</small></div>
    </li>)}
  </ul>
}
