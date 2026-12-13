import { Check, X } from 'lucide-react'
import { dateTime } from '../lib/format'

const steps = ['Submitted', 'Approved', 'Assigned', 'In progress', 'Completed', 'Closed']
const stepIndex: Record<string, number> = { Submitted: 0, Acknowledged: 0, Approved: 1, Assigned: 2, InProgress: 3, WaitingOnResident: 3, Reopened: 3, Resolved: 4, Closed: 5 }

function nextLine(status: string, role: 'resident' | 'admin' | 'staff', autoCloseAt: string | null, supervisor?: string | null) {
  const closes = autoCloseAt ? ` It closes automatically on ${dateTime(autoCloseAt)}.` : ''
  switch (status) {
    case 'Submitted': case 'Acknowledged':
      return role === 'admin' ? 'Next: review the complaint and its evidence, then approve or decline it.' : 'Next: the society office reviews your complaint. You will be notified when it is approved.'
    case 'Approved': return 'Next: a supervisor is assigned to the complaint.'
    case 'Assigned': return `Next: ${supervisor ?? 'the supervisor'} starts work.`
    case 'InProgress': return 'Next: the supervisor marks the work completed with a note or photo.'
    case 'WaitingOnResident': return role === 'resident' ? 'Next: reply with the information the supervisor asked for.' : 'Next: the resident replies, then work continues.'
    case 'Reopened': return 'Next: the supervisor looks at the problem again.'
    case 'Resolved': return role === 'resident' ? `Next: confirm the problem is fixed, or tell us it isn’t.${closes}` : `Next: the resident confirms the fix.${closes}`
    case 'Closed': return 'This complaint is closed.'
    case 'Rejected': return 'This complaint was declined by the society office.'
    case 'Cancelled': return 'This complaint was cancelled.'
    default: return ''
  }
}

/** Six-step progress bar with a one-line hint about what happens next. */
export function StatusTracker({ status, role, autoCloseAt = null, supervisor }: { status: string; role: 'resident' | 'admin' | 'staff'; autoCloseAt?: string | null; supervisor?: string | null }) {
  const ended = status === 'Rejected' || status === 'Cancelled'
  const current = stepIndex[status] ?? 0
  return <div className={`status-tracker ${ended ? 'is-ended' : ''}`}>
    <ol>
      {steps.map((label, i) => {
        const state = ended ? (i === 0 ? 'done' : 'off') : i < current || status === 'Closed' ? 'done' : i === current ? 'current' : 'todo'
        return <li key={label} className={state} aria-current={state === 'current' ? 'step' : undefined}>
          <span>{state === 'done' ? <Check size={13} strokeWidth={3} /> : i + 1}</span><b>{label}</b>
        </li>
      })}
      {ended && <li className="declined"><span><X size={13} strokeWidth={3} /></span><b>{status === 'Rejected' ? 'Declined' : 'Cancelled'}</b></li>}
    </ol>
    <p>{nextLine(status, role, autoCloseAt, supervisor)}</p>
  </div>
}
