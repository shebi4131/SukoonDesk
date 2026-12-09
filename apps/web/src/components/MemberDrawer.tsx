import { useEffect, useRef } from 'react'
import { Check, CheckCircle2, Clock3, Mail, MapPin, MessageCircle, Phone, ShieldAlert, Trash2, X } from 'lucide-react'
import type { Member, Role } from '../lib/types'
import { shortDate, whatsAppHref } from '../lib/format'

type Props = {
  member: Member
  roles: Role[] | undefined
  rolesLoading: boolean
  rolesError: boolean
  roleIds: string[]
  onToggleRole: (id: string) => void
  onStatus: (status: 'Active' | 'Suspended') => void
  statusPending: boolean
  error: string
  onSave: () => void
  saving: boolean
  onDelete?: () => void
  deleting: boolean
  onClose: () => void
}

const initialsOf = (name: string) => name.split(' ').filter(Boolean).map(x => x[0]).slice(0, 2).join('').toUpperCase()
const statusText: Record<string, string> = { Pending: 'Waiting for approval', Active: 'Active', Suspended: 'Suspended' }

/** Side panel for one member: who they are, whether they can sign in, and their roles. */
export function MemberDrawer(p: Props) {
  const { member } = p
  const closeRef = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    closeRef.current?.focus()
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') p.onClose() }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  const pending = member.status === 'Pending'
  const details: Array<{ icon: typeof Mail; label: string; value: string | null; href?: string }> = [
    { icon: Mail, label: 'Email', value: member.email, href: `mailto:${member.email}` },
    { icon: Phone, label: 'Phone', value: member.phoneNumber, href: member.phoneNumber ? `tel:${member.phoneNumber}` : undefined },
    { icon: MessageCircle, label: 'WhatsApp', value: member.whatsAppNumber, href: member.whatsAppNumber ? whatsAppHref(member.whatsAppNumber, `Hello ${member.displayName}`) : undefined },
    { icon: MapPin, label: 'Address', value: member.unitLabel || null },
  ]

  return <div className="drawer-layer" role="dialog" aria-modal="true" aria-labelledby="member-drawer-title">
    <button className="drawer-scrim" onClick={p.onClose} aria-label="Close" tabIndex={-1} />
    <aside className="md-drawer">
      <header className="md-header">
        <span className={`md-avatar ${member.kind === 'Team' ? 'team' : ''}`}>{initialsOf(member.displayName)}</span>
        <div className="md-title">
          <h2 id="member-drawer-title">{member.displayName}</h2>
          <p><span className={`md-status ${member.status.toLowerCase()}`}>{statusText[member.status] ?? member.status}</span><span>{member.kind === 'Team' ? 'Staff member' : 'Resident'}</span>{member.cnic && <span>CNIC {member.cnic}</span>}</p>
        </div>
        <button ref={closeRef} className="icon-button" onClick={p.onClose} aria-label="Close"><X size={18} /></button>
      </header>

      <div className="md-body">
        {pending && <section className="md-approval">
          <div><Clock3 size={18} /><div><strong>This resident is waiting for approval</strong><p>Registered {shortDate(member.joinedAt)}. Check the details below, then approve so they can sign in and submit complaints.</p></div></div>
          <button className="button button-primary" disabled={p.statusPending} onClick={() => p.onStatus('Active')}><CheckCircle2 size={16} /> {p.statusPending ? 'Approving…' : 'Approve resident'}</button>
        </section>}
        {p.error && <div className="form-alert">{p.error}</div>}

        <section className="md-section">
          <h3>Contact and address</h3>
          <dl className="md-details">{details.map(({ icon: Icon, label, value, href }) => <div key={label}>
            <dt><Icon size={15} /> {label}</dt>
            <dd>{value ? href ? <a href={href} target={label === 'WhatsApp' ? '_blank' : undefined} rel="noreferrer">{value}</a> : value : <span className="md-empty">Not provided</span>}</dd>
          </div>)}</dl>
        </section>

        {!pending && <section className="md-section">
          <h3>Sign-in access</h3>
          <p className="md-hint">Suspended members can’t sign in until you make them active again.</p>
          <div className="md-toggle" role="radiogroup" aria-label="Sign-in access">
            {(['Active', 'Suspended'] as const).map(s => <button key={s} role="radio" aria-checked={member.status === s} className={member.status === s ? 'on' : ''} disabled={p.statusPending} onClick={() => member.status !== s && p.onStatus(s)}>{s === 'Active' ? 'Can sign in' : 'Suspended'}</button>)}
          </div>
        </section>}

        <section className="md-section">
          <h3>Roles</h3>
          <p className="md-hint">Giving a resident a staff role moves them to the Team tab.</p>
          <div className="md-roles">
            {p.rolesLoading && <p className="md-hint">Loading roles…</p>}
            {p.rolesError && <p className="field-error">Roles could not be loaded.</p>}
            {p.roles?.map(role => {
              const checked = p.roleIds.includes(role.id)
              return <button type="button" key={role.id} role="checkbox" aria-checked={checked} disabled={!role.isActive} className={`md-role ${checked ? 'checked' : ''}`} onClick={() => p.onToggleRole(role.id)}>
                <span className="md-check">{checked && <Check size={13} strokeWidth={3} />}</span>
                <span><strong>{role.name}{!role.isActive && <em> · inactive</em>}</strong>{role.description && <small>{role.description}</small>}</span>
              </button>
            })}
          </div>
        </section>

        {p.onDelete && <section className="md-danger">
          <div><ShieldAlert size={18} /><div><strong>Remove member</strong><p>Removes sign-in and roles permanently. Their complaint history is kept.</p></div></div>
          <button className="button button-danger-ghost" onClick={p.onDelete} disabled={p.deleting}><Trash2 size={15} /> {p.deleting ? 'Removing…' : 'Remove'}</button>
        </section>}
      </div>

      <footer className="md-footer">
        <button className="button button-ghost" onClick={p.onClose}>Close</button>
        <button className="button button-primary" onClick={p.onSave} disabled={p.saving}>{p.saving ? 'Saving…' : 'Save roles'}</button>
      </footer>
    </aside>
  </div>
}
