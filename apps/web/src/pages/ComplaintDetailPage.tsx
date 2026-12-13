import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, MapPin, MessageCircle, Pencil, Phone, Save, Send, Star, Trash2, UserRound, UserRoundCheck, X } from 'lucide-react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, ApiError } from '../lib/api'
import type { ComplaintDetail } from '../lib/types'
import { relativeTime, statusLabel, whatsAppHref } from '../lib/format'
import { useAuth } from '../auth/auth-context'
import { useConfirm } from '../components/ConfirmProvider'
import { StatusTracker } from '../components/StatusTracker'
import { EvidenceGallery } from '../components/EvidenceGallery'
import { ComplaintActions } from '../components/ComplaintActions'
import { ActivityTimeline, KeyDates } from '../components/ComplaintTimeline'
import { PhotoPicker } from '../components/EvidencePicker'

type Assignee = { id: string; displayName: string; email: string; unitLabel: string }
const assignable = ['Approved', 'Assigned', 'InProgress', 'WaitingOnResident', 'Reopened']
const initialsOf = (name: string) => name.split(' ').map(x => x[0]).slice(0, 2).join('')

export function ComplaintDetailPage() {
  const { id } = useParams()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { user, hasPermission } = useAuth()
  const confirm = useConfirm()
  const [comment, setComment] = useState('')
  const [internal, setInternal] = useState(false)
  const [rating, setRating] = useState(0)
  const [feedback, setFeedback] = useState('')
  const [error, setError] = useState('')
  const [replyPhotos, setReplyPhotos] = useState<File[]>([])
  const [editing, setEditing] = useState(false)
  const [editDraft, setEditDraft] = useState({ title: '', description: '', location: '', categoryId: '', priority: 'Normal' })
  const detail = useQuery({ queryKey: ['complaint', id], queryFn: () => api<ComplaintDetail>(`/api/complaints/${id}`), retry: false })
  const canAssign = hasPermission('complaints.assign')
  const assignees = useQuery({ queryKey: ['assignees'], queryFn: () => api<Assignee[]>('/api/members/eligible-assignees'), enabled: canAssign })
  const refresh = () => Promise.all(['complaint', 'complaints', 'dashboard', 'notifications'].map(key => queryClient.invalidateQueries({ queryKey: [key] })))
  const onError = (reason: Error) => setError(reason instanceof ApiError ? reason.message : 'The action could not be completed.')
  const addComment = useMutation({
    mutationFn: async () => {
      const result = await api<{ id: string }>(`/api/complaints/${id}/comments`, { method: 'POST', body: JSON.stringify({ body: comment, isInternal: internal }) })
      for (const photo of replyPhotos) { const body = new FormData(); body.append('file', photo); await api(`/api/complaints/${id}/comments/${result.id}/attachments`, { method: 'POST', body }) }
    },
    onError, onSuccess: async () => { setComment(''); setReplyPhotos([]); setInternal(false); await refresh() },
  })
  const assign = useMutation({ mutationFn: (membershipId: string) => api<void>(`/api/complaints/${id}/assign`, { method: 'POST', body: JSON.stringify({ membershipId, note: '' }) }), onError, onSuccess: refresh })
  const submitFeedback = useMutation({ mutationFn: () => api<void>(`/api/complaints/${id}/feedback`, { method: 'POST', body: JSON.stringify({ rating, comment: feedback }) }), onError, onSuccess: refresh })
  const updateComplaint = useMutation({ mutationFn: () => api<void>(`/api/complaints/${id}`, { method: 'PUT', body: JSON.stringify(editDraft) }), onError, onSuccess: async () => { setEditing(false); await refresh() } })
  const deleteComplaint = useMutation({ mutationFn: () => api<void>(`/api/complaints/${id}`, { method: 'DELETE' }), onSuccess: async () => { await Promise.all(['complaints', 'dashboard'].map(key => queryClient.invalidateQueries({ queryKey: [key] }))); navigate('/app/complaints', { replace: true, state: { notice: item ? `Complaint ${item.number} deleted.` : 'Complaint deleted.' } }) }, onError })
  const [editingId, setEditingId] = useState<string | null>(null)
  const [editText, setEditText] = useState('')
  const editComment = useMutation({
    mutationFn: ({ commentId, body, isInternal }: { commentId: string; body: string; isInternal: boolean }) => api<void>(`/api/complaints/${id}/comments/${commentId}`, { method: 'PUT', body: JSON.stringify({ body: body.trim(), isInternal }) }),
    onError, onSuccess: async () => { setEditingId(null); await refresh() },
  })
  const deleteComment = useMutation({ mutationFn: (commentId: string) => api<void>(`/api/complaints/${id}/comments/${commentId}`, { method: 'DELETE' }), onError, onSuccess: refresh })

  const item = detail.data
  if (detail.isLoading) return <div className="page-loading">Loading complaint…</div>
  if (!item) return <div className="empty-state"><h3>Complaint not found</h3><p>It may not exist, or it is still waiting for approval by the society office.</p><Link to="/app/complaints" className="button button-ghost">Back to complaints</Link></div>

  const role = item.viewer.canApprove ? 'admin' : item.viewer.isOwner ? 'resident' : 'staff'
  const isOwner = item.viewer.isOwner
  const canEditComments = hasPermission('comments.edit')
  const canDeleteComments = hasPermission('comments.delete')
  const inModeration = item.status === 'Submitted' || item.status === 'Acknowledged'

  return <div className="complaint-page">
    <Link className="back-to-list" to="/app/complaints"><ArrowLeft size={16} /> Complaints</Link>
    <header className="complaint-header">
      <div>
        <div className="complaint-chips"><span className="complaint-number">{item.number}</span><i className={`status-chip status-${item.status.toLowerCase()}`}>{statusLabel(item.status)}</i><i className={`priority-badge ${item.priority.toLowerCase()}`}>{item.priority}</i></div>
        <h1>{item.title}</h1>
        <p className="complaint-facts"><span><i style={{ background: item.category.color }} /> {item.category.name}</span>{item.block && <span>{item.block.name}</span>}{item.location && <span><MapPin size={14} /> {item.location}</span>}<span>Submitted {relativeTime(item.createdAt)}</span></p>
      </div>
      <div className="complaint-header-tools">
        {hasPermission('complaints.edit') && <button className="button button-ghost" onClick={() => { setEditDraft({ title: item.title, description: item.description, location: item.location, categoryId: item.category.id, priority: item.priority }); setEditing(true) }}><Pencil size={15} /> Edit</button>}
        {hasPermission('complaints.delete') && <button className="icon-button" aria-label="Delete complaint" onClick={async () => { if (await confirm({ title: `Delete ${item.number}?`, message: 'This permanently removes the complaint and its attachments. This action cannot be undone.', confirmLabel: 'Delete complaint', danger: true })) deleteComplaint.mutate() }}><Trash2 size={16} /></button>}
      </div>
    </header>

    <StatusTracker status={item.status} role={role} autoCloseAt={item.autoCloseAt} supervisor={item.assignedTo?.displayName} />
    {item.status === 'Rejected' && item.declineReason && <div className="form-alert">Declined: {item.declineReason}</div>}
    <ComplaintActions complaint={item} onChanged={refresh} />
    {error && <div className="form-alert">{error}</div>}

    {editing && <section className="panel complaint-edit-panel">
      <div className="panel-heading"><div><h2>Edit complaint</h2><p>Changes are kept in the activity history.</p></div><button className="icon-button" aria-label="Close" onClick={() => setEditing(false)}><X /></button></div>
      <div className="form-grid">
        <label className="full-field">Title<input value={editDraft.title} onChange={e => setEditDraft(x => ({ ...x, title: e.target.value }))} /></label>
        <label>Priority<select value={editDraft.priority} onChange={e => setEditDraft(x => ({ ...x, priority: e.target.value }))}>{['Low', 'Normal', 'High', 'Urgent'].map(x => <option key={x}>{x}</option>)}</select></label>
        <label>Location<input value={editDraft.location} onChange={e => setEditDraft(x => ({ ...x, location: e.target.value }))} /></label>
        <label className="full-field">Description<textarea rows={4} value={editDraft.description} onChange={e => setEditDraft(x => ({ ...x, description: e.target.value }))} /></label>
      </div>
      <button className="button button-primary" disabled={updateComplaint.isPending} onClick={() => updateComplaint.mutate()}><Save size={16} /> Save changes</button>
    </section>}

    <div className="complaint-layout">
      <main className="cd-main">
        <section className="panel complaint-section">
          <h2>What the resident reported</h2>
          <p className="complaint-description">{item.description}</p>
          <h3>Evidence</h3>
          <EvidenceGallery attachments={item.attachments} />
        </section>

        <section className="panel complaint-section">
          <div className="section-heading-row"><h2>Conversation</h2><small>Replies are visible to the resident unless marked internal.</small></div>
          <div className="conversation">
            {item.comments.map(entry => <article className={`comment ${entry.authorMembershipId === user?.membershipId ? 'mine' : ''} ${entry.isInternal ? 'internal' : ''}`} key={entry.id}>
              <span className="comment-avatar">{initialsOf(entry.author)}</span>
              <div>
                <header><strong>{entry.author}</strong>{entry.isInternal && <em>Internal note</em>}<time>{relativeTime(entry.createdAt)}</time>
                  {canEditComments && editingId !== entry.id && <button className="comment-action" aria-label="Edit reply" title="Edit" onClick={() => { setEditingId(entry.id); setEditText(entry.body) }}><Pencil /></button>}
                  {canDeleteComments && <button className="comment-action danger" aria-label="Delete reply" onClick={async () => { if (await confirm({ title: 'Delete this reply?', message: 'The reply and its images will be permanently removed.', confirmLabel: 'Delete reply', danger: true })) deleteComment.mutate(entry.id) }}><Trash2 /></button>}
                </header>
                {editingId === entry.id ? <div className="comment-edit">
                  <textarea autoFocus rows={3} value={editText} onChange={e => setEditText(e.target.value)} aria-label="Edit reply"
                    onKeyDown={e => { if (e.key === 'Escape') setEditingId(null); if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && editText.trim()) editComment.mutate({ commentId: entry.id, body: editText, isInternal: entry.isInternal }) }} />
                  <div><small>Ctrl + Enter to save, Esc to cancel</small><button type="button" className="button button-ghost" onClick={() => setEditingId(null)}>Cancel</button><button type="button" className="button button-primary" disabled={!editText.trim() || editComment.isPending} onClick={() => editComment.mutate({ commentId: entry.id, body: editText, isInternal: entry.isInternal })}>{editComment.isPending ? 'Saving…' : 'Save'}</button></div>
                </div> : <p>{entry.body}</p>}
                {entry.attachments.length > 0 && <EvidenceGallery attachments={entry.attachments} />}
              </div>
            </article>)}
            {!item.comments.length && <div className="conversation-empty"><MessageCircle /><p>No replies yet.</p></div>}
          </div>
          {!inModeration && item.status !== 'Rejected' && <div className="reply-box">
            <textarea rows={3} value={comment} onChange={e => setComment(e.target.value)} placeholder="Write an update or ask a question" />
            <div className="reply-tools">
              <PhotoPicker photos={replyPhotos} onChange={setReplyPhotos} max={1} label="Attach photo" />
              {hasPermission('complaints.view_all') && <label className="check-label"><input type="checkbox" checked={internal} onChange={e => setInternal(e.target.checked)} /> Internal note</label>}
              <button className="button button-primary" disabled={!comment.trim() || addComment.isPending} onClick={() => addComment.mutate()}><Send size={16} /> {addComment.isPending ? 'Posting…' : 'Post reply'}</button>
            </div>
          </div>}
        </section>

        {isOwner && ['Resolved', 'Closed'].includes(item.status) && !item.feedback && <section className="panel complaint-section feedback-box">
          <h2>How was the fix?</h2>
          <div className="star-rating">{[1, 2, 3, 4, 5].map(value => <button key={value} aria-label={`${value} stars`} onClick={() => setRating(value)} className={value <= rating ? 'selected' : ''}><Star /></button>)}</div>
          <textarea rows={3} value={feedback} onChange={e => setFeedback(e.target.value)} placeholder="Anything the team should know? (optional)" />
          <button className="button button-primary" disabled={!rating || submitFeedback.isPending} onClick={() => submitFeedback.mutate()}>Send feedback</button>
        </section>}
      </main>

      <aside className="cd-side">
        <section className="panel side-card">
          <h2>Supervisor</h2>
          {item.assignedTo ? <div className="person-row"><span className="person-avatar"><UserRoundCheck size={18} /></span><div><strong>{item.assignedTo.displayName}</strong><small>{item.assignedTo.email}</small></div></div>
            : <div className="person-row muted"><span className="person-avatar"><UserRound size={18} /></span><div><strong>{inModeration ? 'Assigned after approval' : 'Not assigned yet'}</strong><small>{item.block ? `Routed by ${item.block.name}` : 'No block on this complaint'}</small></div></div>}
          {canAssign && assignable.includes(item.status) && <label className="side-select">Reassign<select value={item.assignedToMembershipId ?? ''} onChange={e => e.target.value && assign.mutate(e.target.value)}><option value="">Choose a supervisor</option>{assignees.data?.map(x => <option value={x.id} key={x.id}>{x.displayName}</option>)}</select></label>}
        </section>

        <section className="panel side-card">
          <h2>Resident</h2>
          <div className="person-row"><span className="person-avatar">{initialsOf(item.resident.displayName)}</span><div><strong>{item.resident.displayName}</strong><small>{item.resident.unitLabel || 'Address not recorded'}</small></div></div>
          <div className="contact-links">
            {item.resident.phone && <a href={`tel:${item.resident.phone}`}><Phone size={14} /> {item.resident.phone}</a>}
            {item.resident.whatsAppNumber && <a className="whatsapp-link" href={whatsAppHref(item.resident.whatsAppNumber, `Hello, regarding your complaint ${item.number}`)} target="_blank" rel="noreferrer"><MessageCircle size={14} /> WhatsApp</a>}
          </div>
        </section>

        <section className="panel side-card">
          <h2>Key dates</h2>
          <KeyDates submittedAt={item.createdAt} approvedAt={item.approvedAt} approvedBy={item.approvedBy} dueAt={inModeration ? null : item.dueAt} resolvedAt={item.resolvedAt} autoCloseAt={item.autoCloseAt} closedAt={item.closedAt} open={!['Closed', 'Rejected', 'Cancelled'].includes(item.status)} />
        </section>

        {item.feedback && <section className="panel side-card received-feedback"><h2>Resident feedback</h2><div>{[1, 2, 3, 4, 5].map(x => <Star key={x} className={x <= item.feedback!.rating ? 'filled' : ''} />)}</div><p>{item.feedback.comment || 'No written feedback.'}</p></section>}

        <section className="panel side-card">
          <h2>Activity</h2>
          <ActivityTimeline events={item.history} />
        </section>
      </aside>
    </div>
  </div>
}
