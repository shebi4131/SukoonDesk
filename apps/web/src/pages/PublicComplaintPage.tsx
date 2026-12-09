import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2, Clock3, Eye, EyeOff, FileImage, LogIn, LogOut, MapPin, MessageSquareText, Search, Send, ShieldCheck, UserPlus } from 'lucide-react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useSociety } from '../lib/society'
import { VoiceRecorder } from '../components/VoiceRecorder'
import { EvidencePicker } from '../components/EvidencePicker'
import { ComplaintPolicy } from '../components/ComplaintPolicy'
import { StatusTracker } from '../components/StatusTracker'
import { EvidenceGallery } from '../components/EvidenceGallery'
import { ResidentBell } from '../components/ResidentBell'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher'
import { Brand } from '../components/Brand'
import { api, ApiError } from '../lib/api'
import type { PublicComplaint, PublicMember, PublicSociety } from '../lib/types'
import { relativeTime, statusLabel } from '../lib/format'

type PublicTab = 'register' | 'sign-in' | 'new' | 'mine' | 'track'

export function PublicComplaintPage() {
  const { societySlug: routeSocietySlug = '' } = useParams()
  const queryClient = useQueryClient()
  const [searchParams] = useSearchParams()
  const singleSociety = useSociety()
  const [tab, setTab] = useState<PublicTab>(() => { const t = searchParams.get('tab'); return t === 'mine' || t === 'track' || t === 'new' ? 'sign-in' : 'register' })
  const [message, setMessage] = useState('')
  const [createdNumber, setCreatedNumber] = useState('')
  const [trackingNumber, setTrackingNumber] = useState('')
  const [tracked, setTracked] = useState<PublicComplaint | null>(null)
  const [busy, setBusy] = useState(false)
  const [showRecovery, setShowRecovery] = useState(false)
  const [showPassword, setShowPassword] = useState(false)
  const [selectedSocietySlug, setSelectedSocietySlug] = useState(routeSocietySlug)
  const [societySearch, setSocietySearch] = useState('')
  const [approvalSubmitted, setApprovalSubmitted] = useState(false)
  const [regProjectId, setRegProjectId] = useState('')
  const [evidence, setEvidence] = useState<{ images: File[]; video: File | null }>({ images: [], video: null })
  const [voice, setVoice] = useState<Blob | null>(null)
  const [policyAccepted, setPolicyAccepted] = useState(false)
  const [blockChoice, setBlockChoice] = useState('')
  const [notFixedOpen, setNotFixedOpen] = useState(false)
  const { data: societies = [] } = useQuery({ queryKey: ['public-societies'], queryFn: () => api<Array<{ id: string; name: string; slug: string }>>('/api/public/societies') })
  const { data: memberSession } = useQuery({ queryKey: ['public-member'], queryFn: () => api<PublicMember>('/api/public/me'), retry: false })
  const member = memberSession
  const effectiveSocietySlug = member?.tenant.slug ?? (selectedSocietySlug || singleSociety.singleSocietySlug || '')
  const { data: society } = useQuery({ queryKey: ['public-society', effectiveSocietySlug], queryFn: () => api<PublicSociety>(`/api/public/societies/${effectiveSocietySlug}`), enabled: !!effectiveSocietySlug, retry: false })
  const { data: complaints = [] } = useQuery({ queryKey: ['public-complaints'], queryFn: () => api<Array<Pick<PublicComplaint, 'number' | 'title' | 'status' | 'priority' | 'location' | 'createdAt' | 'updatedAt' | 'dueAt' | 'category'>>>('/api/public/complaints'), enabled: !!member })

  const visibleTab: PublicTab = member && (tab === 'register' || tab === 'sign-in') ? 'mine' : tab
  useEffect(() => {
    if (!member || (tab !== 'register' && tab !== 'sign-in')) return
    const timer = window.setTimeout(() => setTab('mine'), 0)
    return () => window.clearTimeout(timer)
  }, [member, tab])

  const register = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setMessage('')
    const form = new FormData(event.currentTarget)
    const values = {
      fullName: String(form.get('fullName') ?? '').trim(),
      societySlug: effectiveSocietySlug,
      cnic: String(form.get('cnic') ?? '').trim(),
      phone: String(form.get('phone') ?? '').trim(),
      whatsAppNumber: String(form.get('whatsAppNumber') ?? '').trim(),
      email: String(form.get('email') ?? '').trim(),
      password: String(form.get('password') ?? ''),
      plotNo: String(form.get('plotNo') ?? '').trim(),
      streetNo: String(form.get('streetNo') ?? '').trim(),
      blockId: String(form.get('blockId') ?? ''),
      projectId: String(form.get('projectId') ?? ''),
      notifyByEmail: form.get('notifyByEmail') === 'on',
      notifyByWhatsApp: form.get('notifyByWhatsApp') === 'on',
    }
    const problems: string[] = []
    if (values.fullName.length < 2) problems.push('Enter the member’s full name.')
    if (!values.societySlug) problems.push('Select your society first.')
    if (values.cnic.replace(/\D/g, '').length !== 13) problems.push('CNIC must contain exactly 13 digits.')
    if (values.phone.replace(/\D/g, '').length < 10) problems.push('Enter a valid phone number.')
    if (values.whatsAppNumber.replace(/\D/g, '').length < 10) problems.push('Enter a valid WhatsApp number.')
    if (values.password.length < 8 || !/[A-Z]/.test(values.password) || !/\d/.test(values.password)) problems.push('Password must contain at least 8 characters, one uppercase letter and one number.')
    if (!values.plotNo || !values.streetNo) problems.push('Plot number and street number are required.')
    if (!values.projectId) problems.push('Select your project or phase.')
    if (!values.blockId) problems.push('Select your block.')
    if (!values.notifyByEmail && !values.notifyByWhatsApp) problems.push('Select at least one update channel.')
    if (problems.length) { setMessage(problems.join(' ')); return }
    setBusy(true)
    try {
      await api('/api/public/register', { method: 'POST', body: JSON.stringify(values) })
      setApprovalSubmitted(true); setMessage('')
    } catch (error) {
      const details = error instanceof ApiError ? Object.values(error.details ?? {}).flat() : []
      setMessage(details.length ? details.join(' ') : error instanceof ApiError ? error.message : 'Registration could not be completed.')
    } finally { setBusy(false) }
  }
  const signIn = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setMessage('')
    const values = Object.fromEntries(new FormData(event.currentTarget))
    try { await api('/api/public/sign-in', { method: 'POST', body: JSON.stringify(values) }); await queryClient.invalidateQueries({ queryKey: ['public-member'] }); setTab('mine') }
    catch (error) { setMessage(error instanceof ApiError ? (error.status === 401 ? 'CNIC/email or password is incorrect.' : error.message) : 'Sign in could not be completed.') } finally { setBusy(false) }
  }
  const signOut = async () => { await api('/api/public/sign-out', { method: 'POST' }); queryClient.clear(); setTracked(null); setTab('sign-in') }
  const recoverPassword = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setMessage('')
    const email = String(new FormData(event.currentTarget).get('email') ?? '')
    try { const result = await api<{ message: string }>('/api/auth/forgot-password', { method: 'POST', body: JSON.stringify({ email }) }); setMessage(result.message) }
    catch (error) { setMessage(error instanceof ApiError ? error.message : 'The password email could not be sent.') } finally { setBusy(false) }
  }
  const createComplaint = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setMessage('')
    if (!policyAccepted) { setMessage('Read the complaint rules and tick the box to confirm before submitting.'); return }
    setBusy(true)
    const form = event.currentTarget; const values = new FormData(form)
    const payload = { title: values.get('title'), description: values.get('description'), location: values.get('location'), categoryId: values.get('categoryId'), priority: values.get('priority') || null, policyAccepted: true }
    try {
      const created = await api<{ number: string }>('/api/public/complaints', { method: 'POST', body: JSON.stringify(payload) })
      const files: File[] = [...evidence.images]
      if (voice) { const ext = voice.type.includes('mp4') ? 'm4a' : voice.type.includes('ogg') ? 'ogg' : 'webm'; files.push(new File([voice], `voice-note.${ext}`, { type: voice.type })) }
      if (evidence.video) files.push(evidence.video)
      const failures: string[] = []
      for (const file of files) {
        const body = new FormData(); body.append('file', file)
        try { await api(`/api/public/complaints/${created.number}/attachments`, { method: 'POST', body }) }
        catch (error) { failures.push(`${file.name}: ${error instanceof ApiError ? error.message : 'upload failed'}`) }
      }
      form.reset(); setEvidence({ images: [], video: null }); setVoice(null); setPolicyAccepted(false)
      setCreatedNumber(created.number); setTrackingNumber(created.number); await queryClient.invalidateQueries({ queryKey: ['public-complaints'] })
      if (failures.length) setMessage(`Complaint ${created.number} was submitted, but some files were not attached. ${failures.join(' ')}`)
    } catch (error) { setMessage(error instanceof ApiError ? error.message : 'Complaint could not be registered.') } finally { setBusy(false) }
  }
  const residentDecision = async (action: 'confirm' | 'not-resolved', body = '') => {
    if (!tracked) return
    setBusy(true); setMessage('')
    try {
      await api(`/api/public/complaints/${tracked.number}/${action}`, { method: 'POST', body: JSON.stringify(action === 'confirm' ? {} : { body }) })
      setNotFixedOpen(false)
      await loadComplaint(tracked.number)
      setMessage(action === 'confirm' ? 'Thank you. The complaint is now closed.' : 'Sent back to your supervisor.')
    } catch (error) { setMessage(error instanceof ApiError ? error.message : 'That could not be saved.') } finally { setBusy(false) }
  }
  const saveBlock = async () => {
    if (!member?.projectId || !blockChoice) { setMessage('Select your block.'); return }
    setBusy(true); setMessage('')
    try { await api('/api/public/me/block', { method: 'PUT', body: JSON.stringify({ projectId: member.projectId, blockId: blockChoice }) }); await queryClient.invalidateQueries({ queryKey: ['public-member'] }) }
    catch (error) { setMessage(error instanceof ApiError ? error.message : 'Your block could not be saved.') } finally { setBusy(false) }
  }
  const loadComplaint = async (number = trackingNumber) => {
    setBusy(true); setMessage('')
    try { const result = await api<PublicComplaint>(`/api/public/complaints/${number.trim().toUpperCase()}`); setTracked(result); setTrackingNumber(result.number); setTab('track') }
    catch { setTracked(null); setMessage('No complaint with that number was found in your account.') } finally { setBusy(false) }
  }
  const linkedNumber = searchParams.get('complaint')
  const [openedLink, setOpenedLink] = useState(false)
  useEffect(() => {
    if (!member || !linkedNumber || openedLink) return
    setOpenedLink(true)
    void loadComplaint(linkedNumber)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [member, linkedNumber, openedLink])
  const reply = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); if (!tracked) return; setBusy(true); const form = event.currentTarget; const values = new FormData(form); const body = String(values.get('body') ?? ''); const file = values.get('image')
    try {
      const result = await api<{ id: string }>(`/api/public/complaints/${tracked.number}/comments`, { method: 'POST', body: JSON.stringify({ body }) })
      if (file instanceof File && file.size) { const upload = new FormData(); upload.append('file', file); await api(`/api/public/complaints/${tracked.number}/comments/${result.id}/attachments`, { method: 'POST', body: upload }) }
      form.reset(); await loadComplaint(tracked.number); setMessage('Your update was posted successfully.')
    } catch (error) { setMessage(error instanceof ApiError ? error.message : 'Reply could not be sent.') } finally { setBusy(false) }
  }

  return <div className="public-desk">
    <header className="public-nav"><Brand /><div><LanguageSwitcher variant="nav" /><span><ShieldCheck size={15} /> Secure complaint desk</span>{member && <><ResidentBell onOpenComplaint={number => void loadComplaint(number)} /><strong>{member.fullName}</strong><button onClick={signOut}><LogOut size={15} /> Sign out</button></>}</div></header>
    <section className="public-hero"><div><span className="kicker">{society?.name ?? 'Community service desk'}</span><h1>Tell us what needs attention.</h1><p>Register a concern, attach photos, and follow every update with your unique complaint number.</p><button className="button public-track-cta" onClick={() => { if (member) setTab('track'); else { setTab('sign-in'); setMessage('Sign in with your member account to securely track a complaint.') } }}><Search size={17} /> Track complaint</button></div><div className="public-trust"><span><CheckCircle2 /> Trackable</span><span><Clock3 /> SLA monitored</span><span><ShieldCheck /> Private</span></div></section>
    <main className="public-shell">
      <nav className="public-tabs">{member ? <><button className={visibleTab === 'new' ? 'active' : ''} onClick={() => setTab('new')}><Send /> New complaint</button><button className={visibleTab === 'mine' ? 'active' : ''} onClick={() => setTab('mine')}><MessageSquareText /> My complaints</button><button className={visibleTab === 'track' ? 'active' : ''} onClick={() => setTab('track')}><Search /> Track complaint</button></> : <><button className={visibleTab === 'register' ? 'active' : ''} onClick={() => setTab('register')}><UserPlus /> Register</button><button className={visibleTab === 'sign-in' ? 'active' : ''} onClick={() => setTab('sign-in')}><LogIn /> Member sign in & track</button></>}</nav>
      {message && <div className={`public-message ${createdNumber ? 'success' : ''}`}>{message}</div>}
      {!member && tab === 'register' && <section className="public-card"><div className="public-card-heading"><span><UserPlus /></span><div><h2>Register as a society member</h2><p>{singleSociety.isSingleSociety ? 'Enter your details, plot and block. The society office approves new accounts, usually within an hour.' : 'Select your registered society, then submit your details for administrator approval.'}</p></div></div>{approvalSubmitted ? <div className="approval-success"><CheckCircle2 /><h2>Registration submitted</h2><p>Your account will be activated after your society administrator approves it—normally within 1 hour. You can sign in once approved.</p><button className="button button-primary" onClick={() => { setApprovalSubmitted(false); setTab('sign-in') }}>Go to member sign in</button></div> : <form className="public-form" onSubmit={register}>
        {!singleSociety.isSingleSociety && <div className="society-registration-picker wide"><label>Registered society<input value={societySearch} onChange={event => { setSocietySearch(event.target.value); setSelectedSocietySlug('') }} placeholder="Search and select your society" autoComplete="off" /></label>{societySearch && !selectedSocietySlug && <div className="society-registration-results">{societies.filter(item => `${item.name} ${item.slug}`.toLowerCase().includes(societySearch.toLowerCase())).slice(0, 8).map(item => <button type="button" key={item.id} onClick={() => { setSelectedSocietySlug(item.slug); setSocietySearch(item.name) }}><strong>{item.name}</strong><small>{item.slug}</small></button>)}{!societies.some(item => `${item.name} ${item.slug}`.toLowerCase().includes(societySearch.toLowerCase())) && <span>No registered society found.</span>}</div>}{selectedSocietySlug && <small className="selected-society-note"><ShieldCheck size={14} /> Registration will be sent to {societySearch}.</small>}</div>}
        <label className="wide">Full name<input name="fullName" required minLength={2} autoComplete="name" placeholder="As shown on CNIC" /></label><label>CNIC<input name="cnic" required inputMode="numeric" maxLength={15} placeholder="35202-1234567-1" /></label><label>Phone number<input name="phone" required inputMode="tel" autoComplete="tel" placeholder="03xx xxxxxxx" /></label><label>WhatsApp number<input name="whatsAppNumber" required inputMode="tel" autoComplete="tel" placeholder="03xx xxxxxxx" /></label><label>Email address<input name="email" type="email" required autoComplete="email" placeholder="you@example.com" /></label><label>Password<div className="password-input"><input name="password" type={showPassword ? 'text' : 'password'} required minLength={8} autoComplete="new-password" placeholder="8+ chars, uppercase & number" /><button type="button" onClick={() => setShowPassword(value => !value)} aria-label={showPassword ? 'Hide password' : 'Show password'} title={showPassword ? 'Hide password' : 'Show password'}>{showPassword ? <EyeOff size={18} /> : <Eye size={18} />}</button></div></label>
        <div className="form-divider wide"><span>Property address</span></div><label>Plot number<input name="plotNo" required placeholder="124" /></label><label>Street number<input name="streetNo" required placeholder="12" /></label><label>Project / phase<select name="projectId" required value={regProjectId} onChange={e => setRegProjectId(e.target.value)}><option value="">Select project</option>{society?.projects.map(project => <option key={project.id} value={project.id}>{project.code ? `${project.code} – ` : ''}{project.name}</option>)}</select></label><label>Block<select name="blockId" required disabled={!regProjectId}><option value="">{regProjectId ? 'Select your block' : 'Select project first'}</option>{society?.projects.find(p => p.id === regProjectId)?.blocks.map(block => <option key={block.id} value={block.id}>{block.name}</option>)}</select></label><div className="preference-card wide"><div><strong>Complaint updates</strong><small>Email is enabled by default. WhatsApp updates are optional where supported by your society.</small></div><label><span>Email</span><input name="notifyByEmail" type="checkbox" defaultChecked /></label><label><span>WhatsApp</span><input name="notifyByWhatsApp" type="checkbox" /></label></div><button className="button button-primary wide" disabled={busy}>{busy ? 'Creating account…' : 'Register member account'}</button>
      </form>}</section>}
      {!member && tab === 'sign-in' && <section className="public-card public-auth-card"><div className="public-card-heading"><span><LogIn /></span><div><h2>{showRecovery ? 'Recover your password' : 'Welcome back'}</h2><p>{showRecovery ? 'Enter the email used during member registration.' : 'Use your CNIC or email. We will open your registered society automatically.'}</p></div></div>{showRecovery ? <form className="public-form" onSubmit={recoverPassword}><label className="wide">Email address<input name="email" type="email" required placeholder="you@example.com" /></label><button className="button button-primary wide" disabled={busy}>{busy ? 'Sending…' : 'Email new password'}</button><button type="button" className="text-button wide" onClick={() => setShowRecovery(false)}>Back to member sign in</button></form> : <form className="public-form" onSubmit={signIn}><label className="wide">CNIC or email<input name="identifier" required autoComplete="username" placeholder="35202-1234567-1 or you@example.com" /></label><label className="wide">Password<div className="password-input"><input name="password" type={showPassword ? 'text' : 'password'} required /><button type="button" onClick={() => setShowPassword(value => !value)} aria-label={showPassword ? 'Hide password' : 'Show password'} title={showPassword ? 'Hide password' : 'Show password'}>{showPassword ? <EyeOff size={18} /> : <Eye size={18} />}</button></div></label><button className="button button-primary wide" disabled={busy}>Sign in to complaint desk</button><button type="button" className="text-button wide" onClick={() => setShowRecovery(true)}>Forgot password?</button></form>}</section>}
      {member && tab === 'new' && <section className="public-card"><div className="public-card-heading"><span><Send /></span><div><h2>Register a new complaint</h2><p>Clear details, photos and a short voice note help your block supervisor fix it faster. The society office reviews every complaint first.</p></div></div>{member.membershipStatus === 'Suspended' ? <div className="form-alert">Your account is suspended{member.suspendedUntil ? ` until ${new Date(member.suspendedUntil).toLocaleString()}` : ''}. You can view your complaints but cannot submit new ones. {member.suspensionReason ?? ''}</div> : !member.blockId ? <div className="block-prompt"><strong>Choose your block first</strong><p>Complaints are sent to your block’s supervisor, so we need to know which block your property is in.</p><label>Block<select value={blockChoice} onChange={e => setBlockChoice(e.target.value)}><option value="">Select your block</option>{society?.projects.find(p => p.id === member.projectId)?.blocks.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}</select></label><button type="button" className="button button-primary" disabled={busy || !blockChoice} onClick={saveBlock}>Save my block</button></div> : createdNumber ? <div className="tracking-success"><CheckCircle2 /><span>Complaint registered successfully</span><strong>{createdNumber}</strong><p>Save this number. It is your permanent reference for updates and replies.</p><div><button className="button button-primary" onClick={() => loadComplaint(createdNumber)}>View complaint</button><button className="button button-ghost" onClick={() => setCreatedNumber('')}>Register another</button></div></div> : <form className="public-form" onSubmit={createComplaint}><label className="wide">Complaint title<input name="title" required placeholder="Briefly describe the concern" /></label><label>Category<select name="categoryId" required><option value="">Select category</option>{society?.categories.map(x => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label><label>Priority<select name="priority"><option value="">Category default</option><option>Low</option><option>Normal</option><option>High</option><option>Urgent</option></select></label><label className="wide">Description<textarea name="description" required rows={5} placeholder="What happened, when did it start, and who is affected?" /></label><label className="wide">Location <small>Defaults to your registered property</small><input name="location" placeholder={`${member.plotNo}, Street ${member.streetNo}`} /></label><div className="wide media-field"><strong>Photos and video <small>Optional</small></strong><EvidencePicker images={evidence.images} video={evidence.video} onChange={setEvidence} maxImages={3} maxVideoSeconds={30} /></div><div className="wide media-field"><strong>Voice note <small>Optional</small></strong><VoiceRecorder maxSeconds={60} value={voice} onChange={setVoice} /></div><div className="wide"><ComplaintPolicy rules={singleSociety.policy} /></div><label className="wide policy-accept"><input type="checkbox" checked={policyAccepted} onChange={e => setPolicyAccepted(e.target.checked)} /> I have read the complaint rules and my complaint follows them.</label><button className="button button-primary wide" disabled={busy}>{busy ? 'Registering complaint…' : 'Register complaint & get number'}</button></form>}</section>}
      {member && tab === 'mine' && <section className="public-card"><div className="public-card-heading"><span><MessageSquareText /></span><div><h2>My complaints</h2><p>Every concern registered using your member account.</p></div></div><div className="public-complaint-list">{complaints.map(x => <button key={x.number} onClick={() => loadComplaint(x.number)}><i className={`status-dot status-${x.status.toLowerCase()}`} /><span><strong>{x.title}</strong><small>{x.number} · {x.category} · {relativeTime(x.updatedAt)}</small></span><em className={`status-chip status-${x.status.toLowerCase()}`}>{statusLabel(x.status)}</em></button>)}{complaints.length === 0 && <div className="public-empty"><MessageSquareText /><h3>No complaints yet</h3><p>Your registered complaints will appear here.</p></div>}</div></section>}
      {member && tab === 'track' && <><section className="public-track-bar"><label>Complaint number<input value={trackingNumber} onChange={e => setTrackingNumber(e.target.value.toUpperCase())} placeholder="CMP-2026-123456" /></label><button className="button button-primary" onClick={() => loadComplaint()} disabled={busy || !trackingNumber}>Track complaint <Search size={16} /></button></section>{tracked && <section className="public-detail">
        <header><div><span>{tracked.number}</span><h2>{tracked.title}</h2><p><MapPin /> {[tracked.block, tracked.location, tracked.category].filter(Boolean).join(' · ')}</p></div><em className={`status-chip status-${tracked.status.toLowerCase()}`}>{statusLabel(tracked.status)}</em></header>
        <StatusTracker status={tracked.status} role="resident" autoCloseAt={tracked.autoCloseAt} supervisor={tracked.supervisor?.name} />
        {tracked.status === 'Rejected' && <div className="form-alert">Declined by the society office{tracked.declineReason ? `: ${tracked.declineReason}` : '.'}</div>}
        {tracked.status === 'Resolved' && <div className="resident-confirm">
          <div><strong>Is the problem fixed?</strong><p>Your supervisor marked this complaint completed. Confirm it, or tell us what is still wrong and it goes back to them.</p></div>
          <div className="resident-confirm-actions">
            <button className="button button-primary" disabled={busy} onClick={() => residentDecision('confirm')}><CheckCircle2 size={16} /> Yes, it’s fixed</button>
            <button className="button button-ghost" disabled={busy} onClick={() => setNotFixedOpen(v => !v)}>No, still a problem</button>
          </div>
          {notFixedOpen && <form className="public-reply" onSubmit={e => { e.preventDefault(); residentDecision('not-resolved', String(new FormData(e.currentTarget).get('body') ?? '')) }}><textarea name="body" required minLength={5} placeholder="What is still wrong?" /><button className="button button-primary" disabled={busy}>Send back to supervisor</button></form>}
        </div>}
        <div className="public-detail-grid"><div>
          <section><h3>Your complaint</h3><p>{tracked.description}</p><EvidenceGallery attachments={tracked.attachments} /></section>
          <section><h3>Updates & replies</h3><div className="public-conversation">{tracked.comments.map(x => <article key={x.id}><strong>{x.author}</strong><time>{relativeTime(x.createdAt)}</time><p>{x.body}</p>{x.attachments.length > 0 && <EvidenceGallery attachments={x.attachments} />}</article>)}{!tracked.comments.length && <p className="muted-note">No replies yet.</p>}</div>
            {!['Submitted', 'Acknowledged', 'Rejected', 'Closed'].includes(tracked.status) && member?.membershipStatus !== 'Suspended' && <form className="public-reply" onSubmit={reply}><textarea name="body" required placeholder="Add information or reply to your supervisor" /><label><FileImage /> Attach photo<input name="image" type="file" accept="image/jpeg,image/png,image/webp" /></label><button className="button button-primary" disabled={busy}>{busy ? 'Posting…' : 'Post reply'}</button></form>}
          </section>
        </div><aside>
          {tracked.supervisor && <section className="public-supervisor"><h3>Your supervisor</h3><strong>{tracked.supervisor.name}</strong>{tracked.supervisor.phone && <a href={`tel:${tracked.supervisor.phone}`}>{tracked.supervisor.phone}</a>}</section>}
          <h3>Progress</h3>{tracked.history.map((x, index) => <div className="public-timeline" key={`${x.createdAt}-${index}`}><span /><div><strong>{statusLabel(x.toStatus)}</strong><p>{x.note}</p><small>{relativeTime(x.createdAt)}</small></div></div>)}
        </aside></div>
      </section>}</>}
    </main><footer className="public-footer"><Brand /><span>Private, accountable complaint handling for {society?.name}.</span><span><Link to="/terms">Terms</Link> · <Link to="/privacy">Privacy</Link> · Developed by Codeloom</span></footer>
  </div>
}
