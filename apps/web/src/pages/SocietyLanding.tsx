import { Link } from 'react-router-dom'
import { Check } from 'lucide-react'
import { Brand } from '../components/Brand'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher'
import { useSociety } from '../lib/society'

const journey = [
  { name: 'Submitted', note: 'The society office reviews it' },
  { name: 'Approved', note: 'You get the supervisor’s name and phone' },
  { name: 'Assigned', note: 'Your block supervisor takes it on' },
  { name: 'In progress', note: 'Work is under way' },
  { name: 'Completed', note: 'Supervisor shares a note or photo' },
  { name: 'Closed', note: 'You confirm, or it closes after 24 hours' },
]

/** Resident-first landing used when the deployment serves a single society. */
export function SocietyLanding() {
  const society = useSociety()
  return <div className="society-landing">
    <header className="society-nav">
      <Brand />
      <nav><LanguageSwitcher variant="nav" /><Link to="/sign-in" className="society-staff-link">Staff sign in</Link></nav>
    </header>
    <main>
      <section className="society-hero">
        <div className="society-hero-copy">
          <h1>Report a problem in your block and follow it until it’s fixed.</h1>
          <p>{society.name} residents can register complaints about water, electricity, streets, security and maintenance. The society office reviews each one, then your block supervisor is assigned to it.</p>
          <div className="society-hero-actions">
            <Link to="/public" className="button button-primary button-large">Register a complaint</Link>
            <Link to="/public?tab=mine" className="button button-ghost button-large">Track my complaints</Link>
          </div>
          <p className="society-hero-note">First time here? Register as a resident with your CNIC, plot and block. The office approves new accounts, usually within an hour.</p>
        </div>
        <ol className="society-journey" aria-label="How a complaint moves">
          {journey.map((step, i) => <li key={step.name} className={i === 2 ? 'current' : i < 2 ? 'done' : ''}>
            <span className="journey-dot" aria-hidden="true">{i < 2 ? <Check size={13} strokeWidth={3} /> : i + 1}</span>
            <div><strong>{step.name}</strong><small>{step.note}</small></div>
          </li>)}
        </ol>
      </section>
      {society.policy.length > 0 && <section className="society-policy">
        <h2>Complaint rules</h2>
        <p>Complaints that break these rules are declined. Serious or repeated violations suspend the account for one week.</p>
        <ul>{society.policy.map(rule => <li key={rule}>{rule}</li>)}</ul>
      </section>}
    </main>
    <footer className="society-footer"><span>© {society.name}</span><span><Link to="/terms">Terms</Link><Link to="/privacy">Privacy</Link></span></footer>
  </div>
}
