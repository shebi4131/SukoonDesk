import { useEffect, useMemo, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Bell, CheckCircle2, ChevronDown, ChevronRight, Eye, EyeOff, Inbox, ListChecks, LogOut, MessageSquareText, PlusCircle, Search, ShieldAlert } from 'lucide-react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useSociety } from '../lib/society'
import { useDismiss } from '../lib/useDismiss'
import { VoiceRecorder } from '../components/VoiceRecorder'
import { EvidencePicker, videoUploadsEnabled } from '../components/EvidencePicker'
import { Bi, biOption } from '../components/Bilingual'
import { ComplaintPolicy } from '../components/ComplaintPolicy'
import { ResidentUpdates, useResidentFeed } from '../components/ResidentUpdates'
import { ResidentComplaint } from './resident/ResidentComplaint'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher'
import { Brand } from '../components/Brand'
import { api, ApiError } from '../lib/api'
import type { PublicComplaint, PublicMember, PublicSociety } from '../lib/types'
import { relativeTime, statusLabel } from '../lib/format'
import { DeveloperCredit } from '../components/DeveloperCredit'

type AuthTab = 'sign-in' | 'register'
type HomeTab = 'mine' | 'new' | 'updates'
type ListItem = Pick<PublicComplaint, 'number' | 'title' | 'status' | 'priority' | 'location' | 'createdAt' | 'updatedAt' | 'dueAt' | 'category'>
type Filter = 'open' | 'closed' | 'all'

const moderation = ['Submitted', 'Acknowledged']
const finished = ['Closed', 'Rejected', 'Cancelled']
const stepOf: Record<string, number> = { Submitted: 1, Acknowledged: 1, Approved: 2, Assigned: 3, InProgress: 4, WaitingOnResident: 4, Reopened: 4, Resolved: 5, Closed: 6 }
const firstName = (name: string) => name.split(' ')[0] ?? name
const initialsOf = (name: string) => name.split(' ').filter(Boolean).map(x => x[0]).slice(0, 2).join('').toUpperCase()

function PasswordInput({ name, autoComplete, placeholder, minLength }: { name: string; autoComplete: string; placeholder?: string; minLength?: number }) {
  const [show, setShow] = useState(false)
  return <div className="password-input"><input id={`f-${name}`} name={name} type={show ? 'text' : 'password'} required minLength={minLength} autoComplete={autoComplete} placeholder={placeholder} /><button type="button" onClick={() => setShow(v => !v)} aria-label={show ? 'Hide password' : 'Show password'}>{show ? <EyeOff size={18} /> : <Eye size={18} />}</button></div>
}

function AccountMenu({ name, onSignOut }: { name: string; onSignOut: () => void }) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useDismiss(ref, open, () => setOpen(false))
  return <div className="rp-account" ref={ref}>
    <button type="button" className="rp-account-btn" aria-expanded={open} onClick={() => setOpen(v => !v)}><span className="rp-avatar">{initialsOf(name)}</span><span className="rp-account-name">{firstName(name)}</span><ChevronDown size={15} /></button>
    {open && <div className="rp-menu"><div><strong>{name}</strong><small>Resident</small></div><button type="button" onClick={onSignOut}><LogOut size={16} /> Sign out</button></div>}
  </div>
}

export function PublicComplaintPage() {
  const { societySlug: routeSocietySlug = '' } = useParams()
  const queryClient = useQueryClient()
  const [searchParams] = useSearchParams()
  const singleSociety = useSociety()
  const [authTab, setAuthTab] = useState<AuthTab>(() => searchParams.get('tab') === 'register' || (!searchParams.get('tab') && !searchParams.get('complaint')) ? 'register' : 'sign-in')
  const [homeTab, setHomeTab] = useState<HomeTab>(() => { const t = searchParams.get('tab'); return t === 'new' ? 'new' : t === 'updates' ? 'updates' : 'mine' })
  const [message, setMessage] = useState<{ text: string; tone: 'error' | 'success' } | null>(null)
  const [createdNumber, setCreatedNumber] = useState('')
  const [tracked, setTracked] = useState<PublicComplaint | null>(null)
  const [busy, setBusy] = useState(false)
  const [showRecovery, setShowRecovery] = useState(false)
  const [selectedSocietySlug, setSelectedSocietySlug] = useState(routeSocietySlug)
  const [societySearch, setSocietySearch] = useState('')
  const [approvalSubmitted, setApprovalSubmitted] = useState(false)
  const [regProjectId, setRegProjectId] = useState('')
  const [evidence, setEvidence] = useState<{ images: File[]; video: File | null }>({ images: [], video: null })
  const [voice, setVoice] = useState<Blob | null>(null)
  const [policyAccepted, setPolicyAccepted] = useState(false)
  const [blockChoice, setBlockChoice] = useState('')
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState<Filter>('all')
  const { data: societies = [] } = useQuery({ queryKey: ['public-societies'], queryFn: () => api<Array<{ id: string; name: string; slug: string }>>('/api/public/societies') })
  const memberQuery = useQuery({ queryKey: ['public-member'], queryFn: () => api<PublicMember>('/api/public/me'), retry: false })
  const member = memberQuery.data
  const effectiveSocietySlug = member?.tenant.slug ?? (selectedSocietySlug || singleSociety.singleSocietySlug || '')
  const { data: society } = useQuery({ queryKey: ['public-society', effectiveSocietySlug], queryFn: () => api<PublicSociety>(`/api/public/societies/${effectiveSocietySlug}`), enabled: !!effectiveSocietySlug, retry: false })
  const complaintsQuery = useQuery({ queryKey: ['public-complaints'], queryFn: () => api<ListItem[]>('/api/public/complaints'), enabled: !!member })
  const complaints = useMemo(() => complaintsQuery.data ?? [], [complaintsQuery.data])
  const feed = useResidentFeed(!!member)
  const unread = feed.data?.unreadCount ?? 0
  const suspended = member?.membershipStatus === 'Suspended'
  const flash = (text: string, tone: 'error' | 'success' = 'error') => setMessage({ text, tone })

  const counts = useMemo(() => ({
    review: complaints.filter(x => moderation.includes(x.status)).length,
    open: complaints.filter(x => !finished.includes(x.status)).length,
    closed: complaints.filter(x => finished.includes(x.status)).length,
  }), [complaints])
  const visible = useMemo(() => {
    const q = query.trim().toLowerCase()
    return complaints
      .filter(x => filter === 'all' || (filter === 'open' ? !finished.includes(x.status) : finished.includes(x.status)))
      .filter(x => !q || `${x.number} ${x.title} ${x.category} ${x.location}`.toLowerCase().includes(q))
  }, [complaints, filter, query])

  const goHome = (tab: HomeTab) => { setTracked(null); setHomeTab(tab); setMessage(null); window.scrollTo({ top: 0, behavior: 'smooth' }) }

  const register = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setMessage(null)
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
    if (values.fullName.length < 2) problems.push('Enter your full name.')
    if (!values.societySlug) problems.push('Select your society first.')
    if (values.cnic.replace(/\D/g, '').length !== 13) problems.push('CNIC must contain exactly 13 digits.')
    if (values.phone.replace(/\D/g, '').length < 10) problems.push('Enter a valid phone number.')
    if (values.whatsAppNumber.replace(/\D/g, '').length < 10) problems.push('Enter a valid WhatsApp number.')
    if (values.password.length < 8 || !/[A-Z]/.test(values.password) || !/\d/.test(values.password)) problems.push('Password needs at least 8 characters, one capital letter and one number.')
    if (!values.plotNo || !values.streetNo) problems.push('Plot and street number are required.')
    if (!values.projectId) problems.push('Select your project or phase.')
    if (!values.blockId) problems.push('Select your block.')
    if (!values.notifyByEmail && !values.notifyByWhatsApp) problems.push('Choose at least one way to receive updates.')
    if (problems.length) { flash(problems.join(' ')); return }
    setBusy(true)
    try {
      await api('/api/public/register', { method: 'POST', body: JSON.stringify(values) })
      setApprovalSubmitted(true)
    } catch (error) {
      const details = error instanceof ApiError ? Object.values(error.details ?? {}).flat() : []
      flash(details.length ? details.join(' ') : error instanceof ApiError ? error.message : 'Registration could not be completed.')
    } finally { setBusy(false) }
  }
  const signIn = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setMessage(null)
    const values = Object.fromEntries(new FormData(event.currentTarget))
    try { await api('/api/public/sign-in', { method: 'POST', body: JSON.stringify(values) }); await queryClient.invalidateQueries({ queryKey: ['public-member'] }) }
    catch (error) { flash(error instanceof ApiError ? (error.status === 401 ? 'That CNIC or email and password don’t match an approved account.' : error.message) : 'Sign in could not be completed.') } finally { setBusy(false) }
  }
  const signOut = async () => { await api('/api/public/sign-out', { method: 'POST' }); queryClient.clear(); setTracked(null); setAuthTab('sign-in'); setMessage(null) }
  const recoverPassword = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setMessage(null)
    const email = String(new FormData(event.currentTarget).get('email') ?? '')
    try { const result = await api<{ message: string }>('/api/auth/forgot-password', { method: 'POST', body: JSON.stringify({ email }) }); flash(result.message, 'success') }
    catch (error) { flash(error instanceof ApiError ? error.message : 'The password email could not be sent.') } finally { setBusy(false) }
  }
  const createComplaint = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setMessage(null)
    if (!policyAccepted) { flash('Tick the box to confirm your complaint follows the rules.'); return }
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
      setCreatedNumber(created.number); await queryClient.invalidateQueries({ queryKey: ['public-complaints'] })
      if (failures.length) flash(`Complaint ${created.number} was submitted, but some files were not attached. ${failures.join(' ')}`)
      window.scrollTo({ top: 0, behavior: 'smooth' })
    } catch (error) { flash(error instanceof ApiError ? error.message : 'Complaint could not be registered.') } finally { setBusy(false) }
  }
  const loadComplaint = async (number: string) => {
    setBusy(true); setMessage(null)
    try { const result = await api<PublicComplaint>(`/api/public/complaints/${number.trim().toUpperCase()}`); setTracked(result); window.scrollTo({ top: 0 }) }
    catch { flash(`No complaint ${number.trim().toUpperCase()} was found in your account.`) } finally { setBusy(false) }
  }
  const residentDecision = async (action: 'confirm' | 'not-resolved', body = '') => {
    if (!tracked) return
    setBusy(true); setMessage(null)
    try {
      await api(`/api/public/complaints/${tracked.number}/${action}`, { method: 'POST', body: JSON.stringify(action === 'confirm' ? {} : { body }) })
      await loadComplaint(tracked.number); await queryClient.invalidateQueries({ queryKey: ['public-complaints'] })
      flash(action === 'confirm' ? 'Thank you. The complaint is now closed.' : 'Sent back to your supervisor.', 'success')
    } catch (error) { flash(error instanceof ApiError ? error.message : 'That could not be saved.') } finally { setBusy(false) }
  }
  const sendReply = async (body: string, photos: File[]) => {
    if (!tracked) return false
    setBusy(true); setMessage(null)
    try {
      const result = await api<{ id: string }>(`/api/public/complaints/${tracked.number}/comments`, { method: 'POST', body: JSON.stringify({ body }) })
      for (const photo of photos) { const upload = new FormData(); upload.append('file', photo); await api(`/api/public/complaints/${tracked.number}/comments/${result.id}/attachments`, { method: 'POST', body: upload }) }
      await loadComplaint(tracked.number); flash('Your message was sent.', 'success'); return true
    } catch (error) { flash(error instanceof ApiError ? error.message : 'Your message could not be sent.'); return false } finally { setBusy(false) }
  }
  const saveBlock = async () => {
    if (!member?.projectId || !blockChoice) { flash('Select your block.'); return }
    setBusy(true); setMessage(null)
    try { await api('/api/public/me/block', { method: 'PUT', body: JSON.stringify({ projectId: member.projectId, blockId: blockChoice }) }); await queryClient.invalidateQueries({ queryKey: ['public-member'] }) }
    catch (error) { flash(error instanceof ApiError ? error.message : 'Your block could not be saved.') } finally { setBusy(false) }
  }
  const linkedNumber = searchParams.get('complaint')
  const [openedLink, setOpenedLink] = useState(false)
  useEffect(() => {
    if (!member || !linkedNumber || openedLink) return
    setOpenedLink(true)
    void loadComplaint(linkedNumber)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [member, linkedNumber, openedLink])

  const banner = message && <div className={`rp-flash ${message.tone}`} role={message.tone === 'error' ? 'alert' : 'status'}>{message.tone === 'success' && <CheckCircle2 size={18} />}<span>{message.text}</span><button type="button" onClick={() => setMessage(null)} aria-label="Dismiss">×</button></div>
  const societyName = society?.name ?? (singleSociety.isSingleSociety ? singleSociety.name : 'your society')
  const blocks = society?.projects.find(p => p.id === regProjectId)?.blocks ?? []

  const header = <header className="rp-top">
    <Brand />
    <div className="rp-top-actions">
      <LanguageSwitcher variant="nav" />
      {member && <>
        <button type="button" className="rp-bell" onClick={() => goHome('updates')} aria-label={unread ? `Updates, ${unread} new` : 'Updates'}><Bell size={19} />{unread > 0 && <span>{unread > 9 ? '9+' : unread}</span>}</button>
        <AccountMenu name={member.fullName} onSignOut={signOut} />
      </>}
    </div>
  </header>
  const footer = <footer className="rp-footer"><span>{societyName === 'your society' ? 'SukoonDesk' : societyName} complaint desk</span><span><Link to="/terms">Terms</Link><Link to="/privacy">Privacy</Link><DeveloperCredit /></span></footer>

  if (memberQuery.isLoading) return <div className="rp">{header}<main className="rp-loading" aria-busy="true"><span /></main></div>

  if (!member) return <div className="rp rp-guest">
    {header}
    <main className="rp-auth">
      <section className="rp-intro">
        <p className="rp-society">{societyName === 'your society' ? 'Resident complaint desk' : societyName}</p>
        <h1><Bi en="Report a problem at home and follow it until it’s fixed." ur="گھر کا مسئلہ درج کریں اور حل ہونے تک اس پر نظر رکھیں۔" /></h1>
        <ol className="rp-steps">
          <li><strong><Bi layout="row" en="Register once" ur="ایک بار رجسٹر کریں" /></strong><span><Bi en="The society office approves your account, usually within an hour." ur="سوسائٹی آفس عموماً ایک گھنٹے کے اندر آپ کے اکاؤنٹ کی منظوری دیتا ہے۔" /></span></li>
          <li><strong><Bi layout="row" en="Report the problem" ur="مسئلہ درج کریں" /></strong><span><Bi en="Add photos or a voice note so the right person understands it." ur="تصاویر یا وائس نوٹ شامل کریں تاکہ متعلقہ شخص مسئلہ سمجھ سکے۔" /></span></li>
          <li><strong><Bi layout="row" en="Track every step" ur="ہر مرحلے پر نظر رکھیں" /></strong><span><Bi en="Your block supervisor is assigned and you’re notified at each stage." ur="آپ کے بلاک کا سپروائزر مقرر ہوتا ہے اور ہر مرحلے پر آپ کو اطلاع دی جاتی ہے۔" /></span></li>
        </ol>
      </section>

      <section className="rp-auth-card">
        {!showRecovery && !approvalSubmitted && <div className="rp-switch" role="tablist">
          <button role="tab" aria-selected={authTab === 'sign-in'} className={authTab === 'sign-in' ? 'on' : ''} onClick={() => { setAuthTab('sign-in'); setMessage(null) }}>Sign in</button>
          <button role="tab" aria-selected={authTab === 'register'} className={authTab === 'register' ? 'on' : ''} onClick={() => { setAuthTab('register'); setMessage(null) }}>Register</button>
        </div>}
        {banner}

        {approvalSubmitted ? <div className="rp-done">
          <span className="rp-done-icon"><CheckCircle2 size={30} /></span>
          <h2>Registration sent</h2>
          <p>The society office will check your details and approve your account, normally within an hour. We’ll email you when it’s active.</p>
          <button className="button button-primary" onClick={() => { setApprovalSubmitted(false); setAuthTab('sign-in') }}>Go to sign in</button>
        </div> : showRecovery ? <form className="rp-form" onSubmit={recoverPassword}>
          <div className="rp-form-head"><h2>Reset your password</h2><p>Enter the email you registered with. We’ll send you a new temporary password.</p></div>
          <div className="rp-field"><label htmlFor="f-recover">Email address</label><input id="f-recover" name="email" type="email" required autoComplete="email" placeholder="you@example.com" /></div>
          <button className="button button-primary rp-submit" disabled={busy}>{busy ? 'Sending…' : 'Email a new password'}</button>
          <button type="button" className="text-button" onClick={() => { setShowRecovery(false); setMessage(null) }}>Back to sign in</button>
        </form> : authTab === 'sign-in' ? <form className="rp-form" onSubmit={signIn}>
          <div className="rp-form-head"><h2>Welcome back</h2><p>Sign in with your CNIC or email to see your complaints.</p></div>
          <div className="rp-field"><label htmlFor="f-identifier">CNIC or email</label><input id="f-identifier" name="identifier" required autoComplete="username" placeholder="35202-1234567-1" /></div>
          <div className="rp-field"><div className="rp-label-row"><label htmlFor="f-password">Password</label><button type="button" className="text-button" onClick={() => { setShowRecovery(true); setMessage(null) }}>Forgot password?</button></div><PasswordInput name="password" autoComplete="current-password" /></div>
          <button className="button button-primary rp-submit" disabled={busy}>{busy ? 'Signing in…' : 'Sign in'}</button>
          <p className="rp-alt">New resident? <button type="button" className="text-button" onClick={() => { setAuthTab('register'); setMessage(null) }}>Register your home</button></p>
        </form> : <form className="rp-form" onSubmit={register} noValidate>
          <div className="rp-form-head"><h2>Register your home</h2><p>{singleSociety.isSingleSociety ? 'Use the details on your CNIC. The society office approves new accounts.' : 'Find your society, then enter your details for the society office to approve.'}</p></div>

          {!singleSociety.isSingleSociety && <div className="society-registration-picker rp-field"><label htmlFor="f-society">Society</label><input id="f-society" value={societySearch} onChange={event => { setSocietySearch(event.target.value); setSelectedSocietySlug('') }} placeholder="Search for your society" autoComplete="off" />{societySearch && !selectedSocietySlug && <div className="society-registration-results">{societies.filter(item => `${item.name} ${item.slug}`.toLowerCase().includes(societySearch.toLowerCase())).slice(0, 8).map(item => <button type="button" key={item.id} onClick={() => { setSelectedSocietySlug(item.slug); setSocietySearch(item.name) }}><strong>{item.name}</strong><small>{item.slug}</small></button>)}{!societies.some(item => `${item.name} ${item.slug}`.toLowerCase().includes(societySearch.toLowerCase())) && <span>No society matches that name.</span>}</div>}</div>}

          <fieldset className="rp-fieldset"><legend>About you</legend>
            <div className="rp-field span-2"><label htmlFor="f-fullName">Full name</label><input id="f-fullName" name="fullName" required minLength={2} autoComplete="name" placeholder="As shown on your CNIC" /></div>
            <div className="rp-field"><label htmlFor="f-cnic">CNIC</label><input id="f-cnic" name="cnic" required inputMode="numeric" maxLength={15} placeholder="35202-1234567-1" /></div>
            <div className="rp-field"><label htmlFor="f-email">Email</label><input id="f-email" name="email" type="email" required autoComplete="email" placeholder="you@example.com" /></div>
            <div className="rp-field"><label htmlFor="f-phone">Phone</label><input id="f-phone" name="phone" required inputMode="tel" autoComplete="tel" placeholder="03xx xxxxxxx" /></div>
            <div className="rp-field"><label htmlFor="f-whatsAppNumber">WhatsApp</label><input id="f-whatsAppNumber" name="whatsAppNumber" required inputMode="tel" placeholder="03xx xxxxxxx" /></div>
            <div className="rp-field span-2"><label htmlFor="f-password">Password</label><PasswordInput name="password" autoComplete="new-password" minLength={8} placeholder="At least 8 characters, a capital letter and a number" /></div>
          </fieldset>

          <fieldset className="rp-fieldset"><legend>Your home</legend>
            <div className="rp-field"><label htmlFor="f-projectId">Project or phase</label><select id="f-projectId" name="projectId" required value={regProjectId} onChange={e => setRegProjectId(e.target.value)}><option value="">Select</option>{society?.projects.map(project => <option key={project.id} value={project.id}>{project.code ? `${project.code} – ` : ''}{project.name}</option>)}</select></div>
            <div className="rp-field"><label htmlFor="f-blockId">Block</label><select id="f-blockId" name="blockId" required disabled={!regProjectId}><option value="">{regProjectId ? (blocks.length ? 'Select' : 'No blocks yet') : 'Choose a phase first'}</option>{blocks.map(block => <option key={block.id} value={block.id}>{block.name}</option>)}</select></div>
            <div className="rp-field"><label htmlFor="f-plotNo">Plot number</label><input id="f-plotNo" name="plotNo" required placeholder="124" /></div>
            <div className="rp-field"><label htmlFor="f-streetNo">Street number</label><input id="f-streetNo" name="streetNo" required placeholder="12" /></div>
          </fieldset>

          <fieldset className="rp-fieldset"><legend>Send me updates by</legend>
            <div className="rp-checks span-2">
              <label className="rp-check"><input name="notifyByEmail" type="checkbox" defaultChecked /><span>Email</span></label>
              <label className="rp-check"><input name="notifyByWhatsApp" type="checkbox" /><span>WhatsApp</span></label>
            </div>
          </fieldset>
          <button className="button button-primary rp-submit" disabled={busy}>{busy ? 'Sending registration…' : 'Send registration'}</button>
          <p className="rp-alt">Already registered? <button type="button" className="text-button" onClick={() => { setAuthTab('sign-in'); setMessage(null) }}>Sign in</button></p>
        </form>}
      </section>
    </main>
    {footer}
  </div>

  return <div className="rp rp-member">
    {header}
    <main className="rp-app">
      {banner}
      {suspended && <div className="rp-suspended"><ShieldAlert size={20} /><div><strong>Your account is suspended{member.suspendedUntil ? ` until ${new Date(member.suspendedUntil).toLocaleString()}` : ''}.</strong><p>You can still see your complaints, but you can’t submit new ones or send messages.{member.suspensionReason ? ` Reason: ${member.suspensionReason}` : ''}</p></div></div>}

      {tracked ? <ResidentComplaint complaint={tracked} residentName={member.fullName} canReply={!suspended} busy={busy}
        onBack={() => goHome('mine')} onConfirm={() => residentDecision('confirm')} onNotFixed={reason => residentDecision('not-resolved', reason)} onReply={sendReply} /> : <>
        <section className="rp-hello">
          <div><h1>Hello, {firstName(member.fullName)}</h1><p>{[`Plot ${member.plotNo}`, `Street ${member.streetNo}`, member.block, member.project?.name].filter(Boolean).join(' · ')}</p></div>
          {homeTab !== 'new' && !suspended && <button className="button button-primary rp-new-btn" onClick={() => { setCreatedNumber(''); goHome('new') }}><PlusCircle size={18} /> New complaint</button>}
        </section>

        <nav className="rp-tabs" aria-label="Sections">
          <button className={homeTab === 'mine' ? 'on' : ''} onClick={() => goHome('mine')}><ListChecks size={18} /> My complaints{counts.open > 0 && <b>{counts.open}</b>}</button>
          <button className={homeTab === 'new' ? 'on' : ''} onClick={() => { setCreatedNumber(''); goHome('new') }}><PlusCircle size={18} /> New complaint</button>
          <button className={homeTab === 'updates' ? 'on' : ''} onClick={() => goHome('updates')}><Bell size={18} /> Updates{unread > 0 && <b className="hot">{unread}</b>}</button>
        </nav>

        {homeTab === 'mine' && <section className="rp-panel">
          <h2 className="rp-panel-title">My complaints</h2>
          <div className="rp-stats">
            <div><strong>{counts.review}</strong><span>Waiting for approval</span></div>
            <div><strong>{counts.open - counts.review}</strong><span>Being worked on</span></div>
            <div><strong>{counts.closed}</strong><span>Closed</span></div>
          </div>
          <div className="rp-list-tools">
            <div className="rp-search"><Search size={17} /><input value={query} onChange={e => setQuery(e.target.value)} onKeyDown={e => { if (e.key === 'Enter' && /^[A-Z]{2,}-\d/i.test(query.trim()) && !visible.length) void loadComplaint(query) }} placeholder="Search by number or title" aria-label="Search your complaints" /></div>
            <div className="rp-filter" role="group" aria-label="Show">{(['all', 'open', 'closed'] as Filter[]).map(f => <button key={f} className={filter === f ? 'on' : ''} onClick={() => setFilter(f)}>{f === 'all' ? 'All' : f === 'open' ? 'Open' : 'Closed'}</button>)}</div>
          </div>
          {complaintsQuery.isLoading ? <div className="rp-empty"><p>Loading your complaints…</p></div>
            : complaints.length === 0 ? <div className="rp-empty"><Inbox /><h3>You haven’t reported anything yet</h3><p>When something at home needs attention, report it here and follow it until it’s fixed.</p>{!suspended && <button className="button button-primary" onClick={() => goHome('new')}><PlusCircle size={17} /> Report a problem</button>}</div>
            : visible.length === 0 ? <div className="rp-empty"><p>No complaints match. Try another number or clear the search.</p></div>
            : <ul className="rp-list">{visible.map(x => <li key={x.number}><button type="button" onClick={() => loadComplaint(x.number)}>
              <span className="rp-item-top"><em className={`status-chip status-${x.status.toLowerCase()}`}>{statusLabel(x.status)}</em><time dateTime={x.updatedAt}>Updated {relativeTime(x.updatedAt)}</time></span>
              <strong>{x.title}</strong>
              <span className="rp-item-meta">{x.number} · {x.category}</span>
              {stepOf[x.status] && <span className="rp-steps-bar" aria-label={`Step ${stepOf[x.status]} of 6`}>{[1, 2, 3, 4, 5, 6].map(n => <i key={n} className={n <= stepOf[x.status] ? 'on' : ''} />)}</span>}
              <ChevronRight className="rp-chev" size={18} />
            </button></li>)}</ul>}
        </section>}

        {homeTab === 'updates' && <section className="rp-panel"><h2 className="rp-panel-title">Updates</h2><ResidentUpdates onOpenComplaint={number => void loadComplaint(number)} /></section>}

        {homeTab === 'new' && <section className="rp-panel">
          {suspended ? <div className="rp-empty"><ShieldAlert /><h3>You can’t submit complaints right now</h3><p>Your account is suspended. You can submit again once the suspension ends.</p></div>
          : !member.blockId ? <div className="rp-block-prompt"><h2>Which block is your home in?</h2><p>Complaints go straight to your block’s supervisor, so we need your block first.</p><div className="rp-field"><label htmlFor="f-block-choice">Block</label><select id="f-block-choice" value={blockChoice} onChange={e => setBlockChoice(e.target.value)}><option value="">Select your block</option>{society?.projects.find(p => p.id === member.projectId)?.blocks.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}</select></div><button type="button" className="button button-primary" disabled={busy || !blockChoice} onClick={saveBlock}>Save my block</button></div>
          : createdNumber ? <div className="rp-done">
            <span className="rp-done-icon"><CheckCircle2 size={30} /></span>
            <h2>Complaint sent</h2>
            <p>Your reference number is</p>
            <strong className="rp-ref">{createdNumber}</strong>
            <p>The society office reviews it first. Once approved, it goes to your block supervisor and you’ll get an update here and by email.</p>
            <div className="rp-done-actions"><button className="button button-primary" onClick={() => loadComplaint(createdNumber)}>View complaint</button><button className="button button-ghost" onClick={() => setCreatedNumber('')}>Report another</button></div>
          </div>
          : <form className="rp-form rp-new" onSubmit={createComplaint}>
            <div className="rp-form-head"><h2><Bi en="Report a problem" ur="مسئلہ درج کریں" /></h2><p><Bi className="bi-para" en="Clear details and a photo help your supervisor fix it faster. The society office checks every complaint before it’s sent on." ur="واضح تفصیل اور تصویر سے سپروائزر جلد کام کر سکتا ہے۔ سوسائٹی آفس ہر شکایت آگے بھیجنے سے پہلے چیک کرتا ہے۔" /></p></div>
            <fieldset className="rp-fieldset"><legend><Bi layout="row" en="What’s wrong?" ur="کیا مسئلہ ہے؟" /></legend>
              <div className="rp-field span-2"><label htmlFor="f-title"><Bi layout="row" en="Short title" ur="مختصر عنوان" /></label><input id="f-title" name="title" required maxLength={140} placeholder="Street light not working outside plot 124" /></div>
              <div className="rp-field"><label htmlFor="f-categoryId"><Bi layout="row" en="Category" ur="قسم" /></label><select id="f-categoryId" name="categoryId" required><option value="">{biOption('Select', 'منتخب کریں')}</option>{society?.categories.map(x => <option key={x.id} value={x.id}>{x.name}</option>)}</select></div>
              <div className="rp-field"><label htmlFor="f-priority"><Bi layout="row" en="How urgent?" ur="کتنا فوری ہے؟" /></label><select id="f-priority" name="priority"><option value="">{biOption('Not sure', 'معلوم نہیں')}</option><option value="Low">{biOption('Can wait', 'انتظار ہو سکتا ہے')}</option><option value="Normal">{biOption('Normal', 'عام')}</option><option value="High">{biOption('Soon', 'جلد')}</option><option value="Urgent">{biOption('Urgent – safety risk', 'فوری – حفاظتی خطرہ')}</option></select></div>
              <div className="rp-field span-2"><label htmlFor="f-description"><Bi layout="row" en="Details" ur="تفصیل" /></label><textarea id="f-description" name="description" required rows={4} placeholder="What happened, when it started, and who is affected." /></div>
              <div className="rp-field span-2"><label htmlFor="f-location"><Bi layout="row" en={<>Exact spot <small>Optional</small></>} ur="درست جگہ (اختیاری)" /></label><input id="f-location" name="location" placeholder={`Plot ${member.plotNo}, Street ${member.streetNo}`} /></div>
            </fieldset>
            <fieldset className="rp-fieldset"><legend><Bi layout="row" en={<>Show us <small>Optional</small></>} ur="ہمیں دکھائیں (اختیاری)" /></legend>
              <div className="span-2 rp-media"><span className="rp-media-label">{videoUploadsEnabled
                ? <Bi layout="row" en={<>Photos and video <small>Up to 3 photos and one video of 30 seconds</small></>} ur="تصاویر اور ویڈیو: ۳ تصاویر، ۳۰ سیکنڈ کی ایک ویڈیو" />
                : <Bi layout="row" en={<>Photos <small>Up to 3 photos</small></>} ur="تصاویر: زیادہ سے زیادہ ۳" />}</span><EvidencePicker images={evidence.images} video={evidence.video} onChange={setEvidence} maxImages={3} maxVideoSeconds={30} /></div>
              <div className="span-2 rp-media"><span className="rp-media-label"><Bi layout="row" en={<>Voice note <small>Up to 1 minute</small></>} ur="وائس نوٹ: زیادہ سے زیادہ ایک منٹ" /></span><VoiceRecorder maxSeconds={60} value={voice} onChange={setVoice} /></div>
            </fieldset>
            <div className="rp-policy"><ComplaintPolicy rules={singleSociety.policy} urdu={singleSociety.policyUrdu} /><label className="rp-check strong"><input type="checkbox" checked={policyAccepted} onChange={e => setPolicyAccepted(e.target.checked)} /><Bi en="My complaint follows these rules." ur="میری شکایت ان قواعد کے مطابق ہے۔" /></label></div>
            <button className="button button-primary rp-submit" disabled={busy}>{busy ? <Bi en="Sending complaint…" ur="شکایت بھیجی جا رہی ہے…" /> : <Bi en="Send complaint" ur="شکایت بھیجیں" />}</button>
          </form>}
        </section>}
      </>}
    </main>

    <nav className="rp-bottom" aria-label="Sections">
      <button className={!tracked && homeTab === 'mine' ? 'on' : ''} onClick={() => goHome('mine')}><MessageSquareText size={21} /><span>Complaints</span></button>
      <button className={`rp-bottom-new ${!tracked && homeTab === 'new' ? 'on' : ''}`} onClick={() => { setCreatedNumber(''); goHome('new') }} disabled={suspended}><PlusCircle size={26} /><span>Report</span></button>
      <button className={!tracked && homeTab === 'updates' ? 'on' : ''} onClick={() => goHome('updates')}><span className="rp-bottom-icon"><Bell size={21} />{unread > 0 && <b>{unread > 9 ? '9+' : unread}</b>}</span><span>Updates</span></button>
    </nav>
    {footer}
  </div>
}
