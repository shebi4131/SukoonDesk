import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { Ban, CheckCircle2, CircleCheckBig, Clock3, Play, RotateCcw, ThumbsDown, X } from 'lucide-react'
import { api, ApiError } from '../lib/api'
import type { ComplaintCategory, ComplaintDetail } from '../lib/types'

const declineReasons = [
  ['PolicyViolation', 'Breaks the complaint rules'], ['AbusiveLanguage', 'Abusive or offensive language'], ['Duplicate', 'Duplicate of another complaint'],
  ['NotSocietyMatter', 'Not a society matter'], ['InsufficientDetail', 'Not enough detail to act on'], ['Other', 'Other reason'],
] as const

type Panel = 'approve' | 'decline' | 'complete' | 'waiting' | 'not-resolved' | null

/** The actions this viewer may take right now, as one bar. Each opens a small inline form when it needs input. */
export function ComplaintActions({ complaint, onChanged }: { complaint: ComplaintDetail; onChanged: () => Promise<unknown> | void }) {
  const [panel, setPanel] = useState<Panel>(null)
  const [error, setError] = useState('')
  const [categoryId, setCategoryId] = useState(complaint.category.id)
  const [priority, setPriority] = useState(complaint.priority)
  const [reason, setReason] = useState<string>('PolicyViolation')
  const [note, setNote] = useState('')
  const [suspend, setSuspend] = useState(false)
  const [photos, setPhotos] = useState<File[]>([])
  const allowed = new Set(complaint.viewer.allowed)
  const categories = useQuery({ queryKey: ['categories'], queryFn: () => api<ComplaintCategory[]>('/api/categories/'), enabled: panel === 'approve' })

  const done = async () => { setPanel(null); setNote(''); setPhotos([]); setSuspend(false); setError(''); await onChanged() }
  const fail = (e: Error) => setError(e instanceof ApiError ? e.message : 'The action could not be completed.')
  const post = useMutation({ mutationFn: ({ path, body }: { path: string; body: unknown }) => api<void>(`/api/complaints/${complaint.id}/${path}`, { method: 'POST', body: JSON.stringify(body) }), onSuccess: done, onError: fail })
  const complete = useMutation({
    mutationFn: () => { const body = new FormData(); body.append('note', note); photos.forEach(p => body.append('photos', p)); return api<void>(`/api/complaints/${complaint.id}/complete`, { method: 'POST', body }) },
    onSuccess: done, onError: fail,
  })
  const status = (to: string, statusNote = '') => post.mutate({ path: 'status', body: { status: to, note: statusNote } })
  const busy = post.isPending || complete.isPending
  const open = (next: Panel) => { setError(''); setPanel(p => p === next ? null : next) }

  const isModeration = complaint.viewer.canApprove && (complaint.status === 'Submitted' || complaint.status === 'Acknowledged')
  const buttons = [
    isModeration && <button key="approve" className="button button-primary" onClick={() => open('approve')}><CheckCircle2 size={16} /> Approve</button>,
    isModeration && <button key="decline" className="button button-danger-ghost" onClick={() => open('decline')}><Ban size={16} /> Decline</button>,
    !isModeration && allowed.has('InProgress') && <button key="start" className="button button-primary" disabled={busy} onClick={() => status('InProgress')}><Play size={16} /> {complaint.status === 'WaitingOnResident' ? 'Resume work' : 'Start work'}</button>,
    !isModeration && allowed.has('Resolved') && !complaint.viewer.isOwner && <button key="complete" className="button button-primary" onClick={() => open('complete')}><CircleCheckBig size={16} /> Mark completed</button>,
    !isModeration && allowed.has('WaitingOnResident') && <button key="waiting" className="button button-ghost" onClick={() => open('waiting')}><Clock3 size={16} /> Ask resident</button>,
    complaint.status === 'Resolved' && allowed.has('Closed') && <button key="confirm" className="button button-primary" disabled={busy} onClick={() => status('Closed', 'Resident confirmed the problem is fixed.')}><CheckCircle2 size={16} /> Confirm fixed</button>,
    complaint.status === 'Resolved' && allowed.has('Reopened') && <button key="not-resolved" className="button button-ghost" onClick={() => open('not-resolved')}><ThumbsDown size={16} /> Not fixed</button>,
    complaint.status === 'Closed' && allowed.has('Reopened') && <button key="reopen" className="button button-ghost" disabled={busy} onClick={() => status('Reopened', 'Reopened by the administration.')}><RotateCcw size={16} /> Reopen</button>,
  ].filter(Boolean)

  if (!buttons.length) return null
  return <section className="action-bar" aria-label="Complaint actions">
    <div className="action-buttons">{buttons}</div>
    {error && <div className="form-alert">{error}</div>}
    {panel === 'approve' && <form className="action-panel" onSubmit={e => { e.preventDefault(); post.mutate({ path: 'approve', body: { categoryId, priority } }) }}>
      <p>Once approved, the resident is notified and the complaint goes to {complaint.block ? `the supervisor of ${complaint.block.name}` : 'the assignment queue'}.</p>
      <div className="form-grid">
        <label>Category<select value={categoryId} onChange={e => setCategoryId(e.target.value)}>{(categories.data ?? [complaint.category]).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
        <label>Priority<select value={priority} onChange={e => setPriority(e.target.value)}>{['Low', 'Normal', 'High', 'Urgent'].map(p => <option key={p}>{p}</option>)}</select></label>
      </div>
      <div className="action-panel-buttons"><button type="button" className="button button-ghost" onClick={() => setPanel(null)}><X size={15} /> Cancel</button><button className="button button-primary" disabled={busy}>{busy ? 'Approving…' : 'Approve and notify'}</button></div>
    </form>}
    {panel === 'decline' && <form className="action-panel" onSubmit={e => { e.preventDefault(); post.mutate({ path: 'decline', body: { reason, note, suspend } }) }}>
      <label>Reason<select value={reason} onChange={e => setReason(e.target.value)}>{declineReasons.map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
      <label>Message to the resident <small>Optional</small><textarea rows={3} value={note} onChange={e => setNote(e.target.value)} placeholder="Explain what was wrong so they can submit a better complaint." /></label>
      <label className="check-label danger-check"><input type="checkbox" checked={suspend} onChange={e => setSuspend(e.target.checked)} /> Also suspend this resident for 1 week. They can still view their complaints but cannot submit or reply.</label>
      <div className="action-panel-buttons"><button type="button" className="button button-ghost" onClick={() => setPanel(null)}><X size={15} /> Cancel</button><button className="button button-danger" disabled={busy}>{suspend ? 'Decline and suspend 1 week' : 'Decline complaint'}</button></div>
    </form>}
    {panel === 'complete' && <form className="action-panel" onSubmit={e => { e.preventDefault(); if (note.trim().length < 10 && !photos.length) { setError('Write a note of at least 10 characters or attach a photo of the finished work.'); return } complete.mutate() }}>
      <label>What was done<textarea rows={3} value={note} onChange={e => setNote(e.target.value)} placeholder="Replaced the damaged pipe and tested the water pressure." /></label>
      <label>Proof photos <small>Up to 3</small><input type="file" accept="image/jpeg,image/png,image/webp" multiple onChange={e => setPhotos(Array.from(e.target.files ?? []).slice(0, 3))} /></label>
      <p className="muted-note">The resident is asked to confirm. If they don’t respond, the complaint closes automatically after 24 hours.</p>
      <div className="action-panel-buttons"><button type="button" className="button button-ghost" onClick={() => setPanel(null)}><X size={15} /> Cancel</button><button className="button button-primary" disabled={busy}>{busy ? 'Saving…' : 'Mark completed'}</button></div>
    </form>}
    {panel === 'waiting' && <form className="action-panel" onSubmit={e => { e.preventDefault(); status('WaitingOnResident', note) }}>
      <label>What do you need from the resident?<textarea rows={2} required value={note} onChange={e => setNote(e.target.value)} placeholder="Please share a photo of the meter reading." /></label>
      <div className="action-panel-buttons"><button type="button" className="button button-ghost" onClick={() => setPanel(null)}><X size={15} /> Cancel</button><button className="button button-primary" disabled={busy}>Send request</button></div>
    </form>}
    {panel === 'not-resolved' && <form className="action-panel" onSubmit={e => { e.preventDefault(); status('Reopened', note) }}>
      <label>What is still wrong?<textarea rows={2} required value={note} onChange={e => setNote(e.target.value)} /></label>
      <div className="action-panel-buttons"><button type="button" className="button button-ghost" onClick={() => setPanel(null)}><X size={15} /> Cancel</button><button className="button button-primary" disabled={busy}>Send back to supervisor</button></div>
    </form>}
  </section>
}
