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
