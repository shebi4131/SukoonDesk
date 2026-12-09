import { useState } from 'react'
import type { FormEvent } from 'react'
import { ArrowLeft, CheckCircle2, Copy, MapPin, MessageSquareText, Phone, Send, Tag, UserRoundCheck } from 'lucide-react'
import type { PublicComplaint } from '../../lib/types'
import { relativeTime, statusLabel } from '../../lib/format'
import { StatusTracker } from '../../components/StatusTracker'
import { EvidenceGallery } from '../../components/EvidenceGallery'
import { PhotoPicker } from '../../components/EvidencePicker'
import { ActivityTimeline, KeyDates } from '../../components/ComplaintTimeline'

type Props = {
  complaint: PublicComplaint
  residentName: string
  canReply: boolean
  busy: boolean
  onBack: () => void
  onConfirm: () => void
  onNotFixed: (reason: string) => void
  onReply: (body: string, photos: File[]) => Promise<boolean>
}

const initialsOf = (name: string) => name.split(' ').filter(Boolean).map(x => x[0]).slice(0, 2).join('').toUpperCase()

/** One complaint as the resident sees it: where it stands, what they reported, and the conversation. */
export function ResidentComplaint({ complaint: c, residentName, canReply, busy, onBack, onConfirm, onNotFixed, onReply }: Props) {
  const [notFixed, setNotFixed] = useState(false)
  const [reason, setReason] = useState('')
  const [reply, setReply] = useState('')
  const [photos, setPhotos] = useState<File[]>([])
  const [copied, setCopied] = useState(false)
  const replyOpen = canReply && !['Submitted', 'Acknowledged', 'Rejected', 'Closed', 'Cancelled'].includes(c.status)
  const copy = async () => { try { await navigator.clipboard.writeText(c.number); setCopied(true); window.setTimeout(() => setCopied(false), 1600) } catch { /* clipboard unavailable */ } }
  const send = async (e: FormEvent) => { e.preventDefault(); if (await onReply(reply, photos)) { setReply(''); setPhotos([]) } }

  return <div className="rc">
    <button type="button" className="rc-back" onClick={onBack}><ArrowLeft size={17} /> My complaints</button>

    <header className="rc-head">
      <div className="rc-ref"><button type="button" onClick={copy} title="Copy complaint number">{c.number} <Copy size={13} /></button>{copied && <span role="status">Copied</span>}</div>
      <h1>{c.title}</h1>
      <div className="rc-meta">
        <em className={`status-chip status-${c.status.toLowerCase()}`}>{statusLabel(c.status)}</em>
        <span><Tag size={14} /> {c.category}</span>
        {(c.block || c.location) && <span><MapPin size={14} /> {[c.location, c.block].filter(Boolean).join(', ')}</span>}
        <span>Submitted {relativeTime(c.createdAt)}</span>
      </div>
    </header>

    <section className="rc-card rc-progress"><StatusTracker status={c.status} role="resident" autoCloseAt={c.autoCloseAt} supervisor={c.supervisor?.name} /></section>

    {c.status === 'Rejected' && <div className="rc-alert danger"><strong>The society office declined this complaint.</strong>{c.declineReason && <p>{c.declineReason}</p>}</div>}

    {c.status === 'Resolved' && <section className="rc-confirm">
      <div><CheckCircle2 size={22} /><div><h2>Is the problem fixed?</h2><p>Your supervisor marked the work completed. Confirm it, or tell us what is still wrong and it goes back to them.</p></div></div>
      {!notFixed ? <div className="rc-confirm-actions">
        <button className="button button-primary" disabled={busy} onClick={onConfirm}><CheckCircle2 size={17} /> Yes, it’s fixed</button>
        <button className="button button-ghost" disabled={busy || !canReply} onClick={() => setNotFixed(true)}>No, still a problem</button>
      </div> : <form className="rc-form" onSubmit={e => { e.preventDefault(); onNotFixed(reason) }}>
        <label htmlFor="rc-reason">What is still wrong?</label>
        <textarea id="rc-reason" required minLength={5} rows={3} value={reason} onChange={e => setReason(e.target.value)} placeholder="The light still switches off after an hour." />
        <div className="rc-form-actions"><button type="button" className="button button-ghost" onClick={() => setNotFixed(false)}>Cancel</button><button className="button button-primary" disabled={busy}>Send back to supervisor</button></div>
      </form>}
    </section>}

    <div className="rc-grid">
      <div className="rc-main">
        <section className="rc-card">
          <h2>What you reported</h2>
          <p className="rc-desc">{c.description}</p>
          <EvidenceGallery attachments={c.attachments} empty="You didn’t attach photos, a voice note or a video." />
        </section>

        <section className="rc-card">
          <h2><MessageSquareText size={18} /> Messages</h2>
          {c.comments.length ? <div className="rc-thread">{c.comments.map(m => {
            const mine = m.author === residentName
            return <article key={m.id} className={mine ? 'mine' : ''}>
              {!mine && <span className="rc-avatar">{initialsOf(m.author)}</span>}
              <div className="rc-bubble">
                <header><strong>{mine ? 'You' : m.author}</strong><time dateTime={m.createdAt}>{relativeTime(m.createdAt)}</time></header>
                <p>{m.body}</p>
                {m.attachments.length > 0 && <EvidenceGallery attachments={m.attachments} empty={null} compact />}
              </div>
            </article>
          })}</div> : <p className="muted-note">{c.supervisor ? `No messages yet. ${c.supervisor.name} will post updates here.` : 'No messages yet. Your supervisor will post updates here once the complaint is approved.'}</p>}
          {replyOpen && <form className="rc-reply" onSubmit={send}>
            <label htmlFor="rc-reply" className="sr-only">Your message</label>
            <textarea id="rc-reply" required rows={3} value={reply} onChange={e => setReply(e.target.value)} placeholder={c.status === 'WaitingOnResident' ? 'Reply with the information your supervisor asked for' : 'Write a message to your supervisor'} />
            <div className="rc-reply-bar"><PhotoPicker photos={photos} onChange={setPhotos} max={1} label="Photo" /><button className="button button-primary" disabled={busy || !reply.trim()}><Send size={16} /> {busy ? 'Sending…' : 'Send'}</button></div>
          </form>}
        </section>
      </div>

      <aside className="rc-side">
        {c.supervisor && <section className="rc-card rc-person">
          <h2>Your supervisor</h2>
          <div><span className="rc-avatar big"><UserRoundCheck size={20} /></span><div><strong>{c.supervisor.name}</strong><small>Assigned to your block</small></div></div>
          {c.supervisor.phone && <a className="button button-ghost rc-call" href={`tel:${c.supervisor.phone}`}><Phone size={16} /> Call {c.supervisor.phone}</a>}
        </section>}
        <section className="rc-card">
          <h2>Key dates</h2>
          <KeyDates submittedAt={c.createdAt} approvedAt={c.approvedAt} dueAt={c.approvedAt ? c.dueAt : null} resolvedAt={c.resolvedAt} autoCloseAt={c.autoCloseAt} closedAt={c.closedAt} open={!['Closed', 'Rejected', 'Cancelled'].includes(c.status)} />
        </section>
        <section className="rc-card">
          <h2>Activity</h2>
          <ActivityTimeline events={c.history} />
        </section>
      </aside>
    </div>
  </div>
}
