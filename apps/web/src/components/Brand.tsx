import { ShieldCheck } from 'lucide-react'
import { Link } from 'react-router-dom'
import { initials, useSociety } from '../lib/society'

/** Society logos shipped with the app, by society slug. A society without one shows its initials. */
const societyLogos: Record<string, { color: string; white?: string }> = {
  fechs: { color: '/brand/fechs-logo.png', white: '/brand/fechs-logo-white.svg' },
}

export function Brand({ compact = false }: { compact?: boolean }) {
  const society = useSociety()
  const logo = society.singleSocietySlug ? societyLogos[society.singleSocietySlug] : undefined
  if (society.isSingleSociety) return (
    <Link className={`brand brand-society ${logo ? 'has-logo' : ''}`} to="/" aria-label={`${society.name} home`}>
      {logo
        ? <span className="society-logo">
            <img className="society-logo-color" src={logo.color} alt="" width={242} height={300} />
            {logo.white && <img className="society-logo-white" src={logo.white} alt="" width={242} height={300} />}
          </span>
        : <span className="brand-mark society-mark">{initials(society.name)}</span>}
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
