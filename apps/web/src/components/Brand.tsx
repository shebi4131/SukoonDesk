import { ShieldCheck } from 'lucide-react'
import { Link } from 'react-router-dom'
import { initials, useSociety } from '../lib/society'

export function Brand({ compact = false }: { compact?: boolean }) {
  const society = useSociety()
  if (society.isSingleSociety) return (
    <Link className="brand brand-society" to="/" aria-label={`${society.name} home`}>
      <span className="brand-mark society-mark">{initials(society.name)}</span>
      {!compact && <span className="brand-society-text"><b>{society.name}</b><small>Complaint desk</small></span>}
    </Link>
  )
  return (
    <Link className="brand" to="/" aria-label="SukoonDesk home">
      <span className="brand-mark"><ShieldCheck size={compact ? 20 : 24} strokeWidth={2.2} /></span>
      {!compact && <span>Sukoon<span>Desk</span></span>}
    </Link>
  )
}
