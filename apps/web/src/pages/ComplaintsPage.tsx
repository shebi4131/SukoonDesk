import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, ChevronRight, Filter, MapPin, MessageCircle, MessageSquarePlus, Plus, Search, X } from 'lucide-react'
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { api, ApiError } from '../lib/api'
import type { ComplaintCategory, ComplaintSummary } from '../lib/types'
import { shortDate, statusLabel, whatsAppHref } from '../lib/format'
import { useAuth } from '../auth/auth-context'

type ComplaintList = { items: ComplaintSummary[]; total: number; page: number; pageSize: number }
type Draft = { title: string; description: string; location: string; categoryId: string; priority: string; blockId: string }
type BlockOption = { id: string; name: string; isActive: boolean; project: { name: string } }
const emptyDraft: Draft = { title: '', description: '', location: '', categoryId: '', priority: '', blockId: '' }

export function ComplaintsPage() {
  const navigate = useNavigate()
  const location = useLocation()
  const queryClient = useQueryClient()
  // A message handed over by the page we came from, e.g. "Complaint CMP-… deleted."
  const [notice, setNotice] = useState<string>(() => (location.state as { notice?: string } | null)?.notice ?? '')
  useEffect(() => {
    if (!(location.state as { notice?: string } | null)?.notice) return
    navigate(location.pathname + location.search, { replace: true, state: null }) // so a refresh does not repeat it
  }, [location.state, location.pathname, location.search, navigate])
  useEffect(() => {
    if (!notice) return
    const timer = window.setTimeout(() => setNotice(''), 6000)
    return () => window.clearTimeout(timer)
  }, [notice])
  const { hasPermission } = useAuth()
  const [searchParams, setSearchParams] = useSearchParams()
  const canApprove = hasPermission('complaints.approve')
  const assigneeId = searchParams.get('assignee') ?? ''
  const [view, setView] = useState<'queue' | 'all'>(() => searchParams.get('view') === 'queue' ? 'queue' : 'all')
  const [pickedStatus, setStatus] = useState('')
  const status = view === 'queue' ? 'AwaitingApproval' : pickedStatus
  const [search, setSearch] = useState('')
  const [draft, setDraft] = useState<Draft | null>(null)
  const [error, setError] = useState('')
  const query = new URLSearchParams({ ...(status && { status }), ...(search && { search }), ...(assigneeId && { assigneeId }) }).toString()
  const queue = useQuery({ queryKey: ['complaints', 'queue-count'], queryFn: () => api<ComplaintList>('/api/complaints/?status=AwaitingApproval&pageSize=1'), enabled: canApprove })
  const complaints = useQuery({ queryKey: ['complaints', status, search, assigneeId], queryFn: () => api<ComplaintList>(`/api/complaints/?${query}`) })
  const categories = useQuery({ queryKey: ['categories'], queryFn: () => api<ComplaintCategory[]>('/api/categories/') })
  const blockOptions = useQuery({ queryKey: ['blocks'], queryFn: () => api<BlockOption[]>('/api/blocks/'), enabled: !!draft })
  const create = useMutation({
    mutationFn: (value: Draft) => api<{ id: string }>('/api/complaints/', { method: 'POST', body: JSON.stringify({ ...value, priority: value.priority || null }) }),
    onSuccess: async (result) => { setDraft(null); await queryClient.invalidateQueries({ queryKey: ['complaints'] }); navigate(`/app/complaints/${result.id}`) },
    onError: (reason) => setError(reason instanceof ApiError ? reason.message : 'Could not create complaint.'),
  })
  const canCreate = hasPermission('complaints.create')

  return <>
    {notice && <div className="form-alert success page-notice" role="status"><span>{notice}</span><button type="button" className="icon-button" aria-label="Dismiss" onClick={() => setNotice('')}><X size={16} /></button></div>}
    <div className="page-heading"><div><p className="breadcrumb">Operations / Complaints</p><h1>Complaint workspace</h1><p>Receive, assign, and resolve every community concern from one queue.</p></div>{canCreate && <button className="button button-primary" onClick={() => setDraft(emptyDraft)}><MessageSquarePlus size={18} /> New complaint</button>}</div>
    {canApprove && <div className="segmented-tabs" role="tablist"><button role="tab" aria-selected={view === 'all'} className={view === 'all' ? 'active' : ''} onClick={() => setView('all')}>All complaints</button><button role="tab" aria-selected={view === 'queue'} className={view === 'queue' ? 'active' : ''} onClick={() => setView('queue')}>Awaiting approval{!!queue.data?.total && <span className="tab-count">{queue.data.total}</span>}</button></div>}
    {assigneeId && <div className="filter-note">Showing complaints assigned to one supervisor. <button className="link-button" onClick={() => setSearchParams({})}>Show everyone’s</button></div>}
    {view === 'queue' && complaints.data?.items.length === 0 && <section className="panel empty-state"><h2>Nothing waiting for approval</h2><p>New resident complaints appear here first. Nobody else can see them until you approve them.</p></section>}
    <div className="complaint-summary-strip"><span><strong>{complaints.data?.total ?? 0}</strong> Total</span><span><strong>{complaints.data?.items.filter(x => x.isOverdue).length ?? 0}</strong> Overdue in view</span><span><strong>{complaints.data?.items.filter(x => x.status === 'InProgress').length ?? 0}</strong> In progress</span></div>
    <section className="panel table-panel">
      <div className="table-toolbar complaint-toolbar"><div className="search-box"><Search size={18} /><input value={search} onChange={e => setSearch(e.target.value)} placeholder="Search number, title, or location…" /></div><div className="filter-select"><Filter size={16} /><select value={status} disabled={view === 'queue'} onChange={e => setStatus(e.target.value)}><option value="">All statuses</option>{['Submitted','Approved','Assigned','InProgress','WaitingOnResident','Resolved','Closed','Reopened','Rejected','Cancelled'].map(x => <option value={x} key={x}>{statusLabel(x)}</option>)}</select></div></div>
      <div className="complaint-list-head"><span>Concern</span><span>Resident</span><span>Assigned to</span><span>Due</span><span>Status</span><span /></div>
      <div className="complaint-list">{complaints.data?.items.map(item => <div role="button" tabIndex={0} className="complaint-row" key={item.id} onClick={() => navigate(`/app/complaints/${item.id}`)} onKeyDown={event => event.key === 'Enter' && navigate(`/app/complaints/${item.id}`)}><div className="complaint-main"><i style={{ background: item.category.color }} /><span><strong>{item.title}</strong><small>{item.number} · {item.category.name}{item.location && <> · <MapPin size={11} /> {item.location}</>}</small></span>{item.priority === 'Urgent' && <em className="priority-urgent"><AlertTriangle size={12} /> Urgent</em>}</div><span className="resident-contact"><strong>{item.resident}</strong>{item.residentWhatsApp && <a href={whatsAppHref(item.residentWhatsApp, `Hello, regarding your complaint ${item.number}`)} target="_blank" rel="noreferrer" onClick={event => event.stopPropagation()}><MessageCircle size={12} /> {item.residentWhatsApp}</a>}</span><span>{item.assignedTo ?? <em className="unassigned">Unassigned</em>}</span><span className={item.isOverdue ? 'overdue' : ''}>{shortDate(item.dueAt)}</span><span><i className={`status-chip status-${item.status.toLowerCase()}`}>{statusLabel(item.status)}</i></span><ChevronRight size={17} /></div>)}</div>
      {!complaints.isLoading && !complaints.data?.items.length && <div className="empty-state"><MessageSquarePlus /><h3>No complaints found</h3><p>Create the first concern or change your filters.</p>{canCreate && <button className="button button-primary" onClick={() => setDraft(emptyDraft)}><Plus size={16} /> Create complaint</button>}</div>}
    </section>
    {draft && <div className="modal-layer"><button className="drawer-scrim" onClick={() => setDraft(null)} aria-label="Close" /><div className="modal complaint-modal"><div className="modal-heading-row"><div><p className="kicker">New concern</p><h2>Create complaint</h2><p>Give the team enough detail to route and resolve it quickly.</p></div><button className="icon-button" onClick={() => setDraft(null)}><X size={19} /></button></div>{error && <div className="form-alert">{error}</div>}<label>Title<input value={draft.title} onChange={e => setDraft({ ...draft, title: e.target.value })} placeholder="Briefly describe the issue" autoFocus /></label><label>Category<select value={draft.categoryId} onChange={e => setDraft({ ...draft, categoryId: e.target.value })}><option value="">Select category</option>{categories.data?.map(x => <option value={x.id} key={x.id}>{x.name}</option>)}</select></label><label>Block<select required value={draft.blockId} onChange={e => setDraft({ ...draft, blockId: e.target.value })}><option value="">Select block</option>{blockOptions.data?.filter(b => b.isActive).map(b => <option value={b.id} key={b.id}>{b.project.name} · {b.name}</option>)}</select></label><label>Description<textarea rows={5} value={draft.description} onChange={e => setDraft({ ...draft, description: e.target.value })} placeholder="What happened, when did it start, and who is affected?" /></label><div className="form-grid"><label>Location<input value={draft.location} onChange={e => setDraft({ ...draft, location: e.target.value })} placeholder="Block, street, or unit" /></label><label>Priority<select value={draft.priority} onChange={e => setDraft({ ...draft, priority: e.target.value })}><option value="">Category default</option>{['Low','Normal','High','Urgent'].map(x => <option key={x}>{x}</option>)}</select></label></div><div className="modal-actions"><button className="button button-ghost" onClick={() => setDraft(null)}>Cancel</button><button className="button button-primary" disabled={!draft.title || !draft.description || !draft.categoryId || create.isPending} onClick={() => create.mutate(draft)}>{create.isPending ? 'Submitting…' : 'Submit complaint'}</button></div></div></div>}
  </>
}
