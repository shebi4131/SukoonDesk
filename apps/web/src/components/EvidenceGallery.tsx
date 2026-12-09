import { useRef, useState } from 'react'
import { X } from 'lucide-react'
import type { Attachment } from '../lib/types'
import { useDismiss } from '../lib/useDismiss'

/** Photos open in a lightbox; voice notes and videos play inline. */
export function EvidenceGallery({ attachments }: { attachments: Attachment[] }) {
  const [open, setOpen] = useState<Attachment | null>(null)
  const ref = useRef<HTMLDivElement>(null)
  useDismiss(ref, !!open, () => setOpen(null))
  const images = attachments.filter(a => a.contentType.startsWith('image/'))
  const audio = attachments.filter(a => a.contentType.startsWith('audio/'))
  const video = attachments.filter(a => a.contentType.startsWith('video/'))
  if (!attachments.length) return <p className="muted-note">No photos, voice note or video were attached.</p>
  return <div className="evidence-gallery">
    {images.length > 0 && <div className="evidence-images">{images.map(img => <button type="button" key={img.id} onClick={() => setOpen(img)} aria-label={`Open ${img.fileName}`}><img src={img.url} alt={img.fileName} loading="lazy" /></button>)}</div>}
    {audio.map(a => <div className="evidence-media" key={a.id}><small>Voice note</small><audio controls preload="metadata" src={a.url} /></div>)}
    {video.map(v => <div className="evidence-media" key={v.id}><small>Video</small><video controls preload="metadata" src={v.url} /></div>)}
    {open && <div className="lightbox" role="dialog" aria-modal="true" aria-label={open.fileName}><div ref={ref}><img src={open.url} alt={open.fileName} /><button type="button" className="lightbox-close" onClick={() => setOpen(null)} aria-label="Close"><X size={18} /></button></div></div>}
  </div>
}
