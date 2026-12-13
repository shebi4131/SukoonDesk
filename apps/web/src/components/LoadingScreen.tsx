import { initials, useSociety } from '../lib/society'

/** Full-screen boot state. The plot grid fills block by block, echoing the society's site plan. */
export function LoadingScreen({ label = 'Preparing your workspace…' }: { label?: string }) {
  const society = useSociety()
  return (
    <div className="boot-screen" role="status" aria-live="polite">
      <div className="boot-card">
        <span className="boot-monogram" aria-hidden="true">{initials(society.name)}</span>
        <div className="boot-plan" aria-hidden="true">{Array.from({ length: 12 }, (_, i) => <i key={i} style={{ animationDelay: `${(i % 4) * 90 + Math.floor(i / 4) * 140}ms` }} />)}</div>
        <strong>{society.name}</strong>
        <p>{label}</p>
      </div>
      <small className="boot-footer">Complaint desk by SukoonDesk</small>
    </div>
  )
}
