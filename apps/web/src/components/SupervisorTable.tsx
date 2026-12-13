import { Link } from 'react-router-dom'
import type { SupervisorReportRow } from '../lib/types'

const hours = (value: number | null) => value === null ? '—' : value < 48 ? `${value.toFixed(1)} h` : `${(value / 24).toFixed(1)} d`

/** Per-supervisor workload and speed. Each name opens that supervisor's complaints. */
export function SupervisorTable({ rows, compact = false }: { rows: SupervisorReportRow[]; compact?: boolean }) {
  if (!rows.length) return <p className="muted-note">No complaints were assigned in this period.</p>
  return <div className="table-scroll"><table className={`supervisor-table ${compact ? 'compact' : ''}`}>
    <thead><tr>
      <th>Supervisor</th><th className="num">Assigned</th>{!compact && <th className="num">Open</th>}<th>Completed</th><th className="num">Overdue</th>
      {!compact && <th className="num" title="From assignment to work starting">Avg. to start</th>}<th className="num" title="From assignment to marked completed">Avg. to complete</th>
      {!compact && <th className="num">Reopened</th>}{!compact && <th className="num">Rating</th>}
    </tr></thead>
    <tbody>{rows.map(r => <tr key={r.membershipId}>
      <td><Link to={`/app/complaints?assignee=${r.membershipId}`}><strong>{r.name}</strong></Link><small>{r.blocks.length ? r.blocks.join(', ') : 'No block'}</small></td>
      <td className="num">{r.assigned}</td>
      {!compact && <td className="num">{r.open}</td>}
      <td><span className="rate"><span className="rate-bar"><i style={{ width: `${Math.round(r.completionRate * 100)}%` }} /></span><b>{r.completed}</b><small>{Math.round(r.completionRate * 100)}%</small></span></td>
      <td className={`num ${r.overdue ? 'is-overdue' : ''}`}>{r.overdue}</td>
      {!compact && <td className="num">{hours(r.avgHoursToStart)}</td>}
      <td className="num">{hours(r.avgHoursToComplete)}</td>
      {!compact && <td className="num">{r.reopened}</td>}
      {!compact && <td className="num">{r.avgRating === null ? '—' : `${r.avgRating.toFixed(1)} / 5`}</td>}
    </tr>)}</tbody>
  </table></div>
}

const initialsOf = (name: string) => name.split(' ').filter(Boolean).map(x => x[0]).slice(0, 2).join('').toUpperCase()

/** Dashboard summary: one card per supervisor with the four numbers that matter. */
export function SupervisorCards({ rows }: { rows: SupervisorReportRow[] }) {
  return <ul className="sup-cards">{rows.map(r => {
    const rate = Math.round(r.completionRate * 100)
    return <li key={r.membershipId}><Link to={`/app/complaints?assignee=${r.membershipId}`}>
      <div className="sup-who"><span className="sup-avatar">{initialsOf(r.name)}</span><div><strong>{r.name}</strong><small>{r.blocks.length ? r.blocks.join(', ') : 'No block'}</small></div></div>
      <div className="sup-rate"><div><span>Completed</span><b>{r.completed} of {r.assigned}</b></div><span className="sup-bar"><i style={{ width: `${rate}%` }} /></span></div>
      <dl className="sup-stats">
        <div><dt>Open</dt><dd>{r.open}</dd></div>
        <div className={r.overdue ? 'bad' : ''}><dt>Overdue</dt><dd>{r.overdue}</dd></div>
        <div><dt>Avg. fix</dt><dd>{hours(r.avgHoursToComplete)}</dd></div>
      </dl>
    </Link></li>
  })}</ul>
}
