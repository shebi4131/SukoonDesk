import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, Pencil, Plus, Trash2, UserRound, X } from 'lucide-react'
import { api, ApiError } from '../lib/api'
import { useConfirm } from '../components/ConfirmProvider'
import { CategoriesTab } from './CategoriesPage'

type Project = { id: string; name: string; code: string }
type Block = {
  id: string; name: string; code: string; isActive: boolean; sortOrder: number; projectId: string
  project: Project; supervisor: { id: string; displayName: string } | null; openComplaints: number; residents: number
}
type Supervisor = { id: string; displayName: string; email: string }
type UnassignedResident = { id: string; fullName: string; phone: string; plotNo: string; streetNo: string; blockText: string; project: string | null }
type Draft = { id?: string; projectId: string; name: string; code: string; supervisorMembershipId: string; isActive: boolean; sortOrder: number }

export function BlocksRoutingPage() {
  const [tab, setTab] = useState<'blocks' | 'categories'>('blocks')
  return <>
    <div className="page-heading"><div><p className="breadcrumb">Operations / Configuration</p><h1>Blocks & routing</h1><p>Each block has one supervisor. Once the office approves a complaint, it goes straight to the supervisor of the resident’s block.</p></div></div>
    <div className="segmented-tabs" role="tablist">
      <button role="tab" aria-selected={tab === 'blocks'} className={tab === 'blocks' ? 'active' : ''} onClick={() => setTab('blocks')}>Blocks</button>
      <button role="tab" aria-selected={tab === 'categories'} className={tab === 'categories' ? 'active' : ''} onClick={() => setTab('categories')}>Categories</button>
    </div>
    {tab === 'blocks' ? <BlocksTab /> : <CategoriesTab />}
  </>
}

function BlocksTab() {
  const queryClient = useQueryClient()
  const confirm = useConfirm()
  const [draft, setDraft] = useState<Draft | null>(null)
  const [error, setError] = useState('')
  const projects = useQuery({ queryKey: ['projects'], queryFn: () => api<Project[]>('/api/projects/') })
  const blocks = useQuery({ queryKey: ['blocks'], queryFn: () => api<Block[]>('/api/blocks/') })
  const supervisors = useQuery({ queryKey: ['block-supervisors'], queryFn: () => api<Supervisor[]>('/api/blocks/supervisors') })
  const unassigned = useQuery({ queryKey: ['unassigned-residents'], queryFn: () => api<UnassignedResident[]>('/api/blocks/unassigned-residents') })
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['blocks'] })
  const save = useMutation({
    mutationFn: (value: Draft) => api<void>(value.id ? `/api/blocks/${value.id}` : '/api/blocks/', {
      method: value.id ? 'PUT' : 'POST',
      body: JSON.stringify({ ...value, supervisorMembershipId: value.supervisorMembershipId || null }),
    }),
    onSuccess: async () => { setDraft(null); setError(''); await refresh() },
    onError: e => setError(e instanceof ApiError ? e.message : 'The block could not be saved.'),
  })
  const remove = useMutation({
    mutationFn: (id: string) => api<void>(`/api/blocks/${id}`, { method: 'DELETE' }),
    onSuccess: refresh,
    onError: e => setError(e instanceof ApiError ? e.message : 'The block could not be deleted.'),
  })

  const startNew = (projectId = projects.data?.[0]?.id ?? '') => { setError(''); setDraft({ projectId, name: '', code: '', supervisorMembershipId: '', isActive: true, sortOrder: (blocks.data?.length ?? 0) + 1 }) }
  const grouped = (projects.data ?? []).map(project => ({ project, rows: (blocks.data ?? []).filter(b => b.projectId === project.id) }))
  const missingSupervisor = (blocks.data ?? []).filter(b => b.isActive && !b.supervisor).length

  return <>
    <div className="tab-toolbar">
      <p>{blocks.data?.length ?? 0} blocks across {projects.data?.length ?? 0} phases{missingSupervisor > 0 && <span className="inline-warning"><AlertTriangle size={14} /> {missingSupervisor} without a supervisor</span>}</p>
      <button className="button button-primary" onClick={() => startNew()} disabled={!projects.data?.length}><Plus size={18} /> Add block</button>
    </div>
    {error && !draft && <div className="form-alert">{error}</div>}
    {!projects.data?.length && !projects.isLoading && <section className="panel empty-state"><h2>Add a phase first</h2><p>Blocks belong to a project or phase. Create one under Projects & phases, then add its blocks here.</p></section>}
    {grouped.map(({ project, rows }) => <section className="panel block-group" key={project.id}>
      <header><div><h2>{project.name}</h2><small>{rows.length} {rows.length === 1 ? 'block' : 'blocks'}</small></div><button className="button button-ghost" onClick={() => startNew(project.id)}><Plus size={16} /> Add block</button></header>
      {rows.length === 0 ? <p className="block-empty">No blocks yet. Residents of this phase cannot register until it has at least one.</p> :
        <table className="block-table">
          <thead><tr><th>Block</th><th>Supervisor</th><th className="num">Open</th><th className="num">Residents</th><th /></tr></thead>
          <tbody>{rows.map(block => <tr key={block.id} className={block.isActive ? '' : 'inactive'}>
            <td><strong>{block.name}</strong><small>{block.code}{!block.isActive && ' · inactive'}</small></td>
            <td>{block.supervisor ? <span className="block-supervisor"><UserRound size={15} /> {block.supervisor.displayName}</span> : <span className="inline-warning"><AlertTriangle size={14} /> Not assigned</span>}</td>
            <td className="num">{block.openComplaints}</td>
            <td className="num">{block.residents}</td>
            <td className="row-actions">
              <button className="icon-button" aria-label={`Edit ${block.name}`} onClick={() => { setError(''); setDraft({ id: block.id, projectId: block.projectId, name: block.name, code: block.code, supervisorMembershipId: block.supervisor?.id ?? '', isActive: block.isActive, sortOrder: block.sortOrder }) }}><Pencil size={16} /></button>
              <button className="icon-button" aria-label={`Delete ${block.name}`} onClick={async () => { if (await confirm({ title: `Delete ${block.name}?`, message: 'Blocks with residents or complaints cannot be deleted. Deactivate them instead.', confirmLabel: 'Delete block', danger: true })) remove.mutate(block.id) }}><Trash2 size={16} /></button>
            </td>
          </tr>)}</tbody>
        </table>}
    </section>)}

    {!!unassigned.data?.length && <section className="panel block-group">
      <header><div><h2>Residents without a block</h2><small>They are asked to choose their block before their next complaint. You can also set it from Residents & team.</small></div></header>
      <table className="block-table"><thead><tr><th>Resident</th><th>Address</th><th>Phase</th></tr></thead>
        <tbody>{unassigned.data.map(r => <tr key={r.id}><td><strong>{r.fullName}</strong><small>{r.phone}</small></td><td>Plot {r.plotNo}, Street {r.streetNo}{r.blockText ? `, ${r.blockText}` : ''}</td><td>{r.project ?? '—'}</td></tr>)}</tbody>
      </table>
    </section>}

    {draft && <div className="modal-layer"><button className="drawer-scrim" aria-label="Close" onClick={() => setDraft(null)} /><form className="modal" onSubmit={e => { e.preventDefault(); save.mutate(draft) }}>
      <div className="modal-heading-row"><div><h2>{draft.id ? 'Edit block' : 'Add block'}</h2><p>Approved complaints from this block are assigned to its supervisor.</p></div><button type="button" className="icon-button" aria-label="Close" onClick={() => setDraft(null)}><X size={18} /></button></div>
      {error && <div className="form-alert">{error}</div>}
      <label>Project / phase<select value={draft.projectId} onChange={e => setDraft({ ...draft, projectId: e.target.value })} required>{projects.data?.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
      <div className="form-grid"><label>Block name<input value={draft.name} onChange={e => setDraft({ ...draft, name: e.target.value })} placeholder="Block A" required maxLength={80} /></label><label>Code<input value={draft.code} onChange={e => setDraft({ ...draft, code: e.target.value.toUpperCase() })} placeholder="A" required maxLength={20} /></label></div>
      <label>Supervisor<select value={draft.supervisorMembershipId} onChange={e => setDraft({ ...draft, supervisorMembershipId: e.target.value })}><option value="">No supervisor yet</option>{supervisors.data?.map(s => <option key={s.id} value={s.id}>{s.displayName} ({s.email})</option>)}</select><small className="field-hint">Without a supervisor, approved complaints wait for manual assignment.</small></label>
      <div className="form-grid"><label>Display order<input type="number" value={draft.sortOrder} onChange={e => setDraft({ ...draft, sortOrder: Number(e.target.value) })} /></label><label className="check-label inline-check"><input type="checkbox" checked={draft.isActive} onChange={e => setDraft({ ...draft, isActive: e.target.checked })} /> Active</label></div>
      <div className="modal-actions"><button type="button" className="button button-ghost" onClick={() => setDraft(null)}>Cancel</button><button className="button button-primary" disabled={save.isPending}>{save.isPending ? 'Saving…' : 'Save block'}</button></div>
    </form></div>}
  </>
}
