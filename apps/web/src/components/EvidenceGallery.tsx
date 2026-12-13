import { useState } from 'react'
import { Expand, Mic, Video } from 'lucide-react'
import type { Attachment } from '../lib/types'
import { Lightbox } from './Lightbox'
import { withArea } from '../lib/api'

/** Photos as tappable tiles that open a full-screen viewer; voice notes and videos play inline. */
export function EvidenceGallery({ attachments, empty = 'No photos, voice note or video were attached.', compact = false }: { attachments: Attachment[]; empty?: string | null; compact?: boolean }) {
  const [open, setOpen] = useState<number | null>(null)
  const images = attachments.filter(a => a.contentType.startsWith('image/'))
  const audio = attachments.filter(a => a.contentType.startsWith('audio/'))
  const video = attachments.filter(a => a.contentType.startsWith('video/'))
  if (!attachments.length) return empty ? <p className="muted-note">{empty}</p> : null
  return <div className={`eg ${compact ? 'compact' : ''}`}>
    {images.length > 0 && <div className={`eg-photos n${Math.min(images.length, 3)}`}>
      {images.map((img, i) => <button type="button" key={img.id} className="eg-photo" onClick={() => setOpen(i)} aria-label={`View photo ${i + 1} of ${images.length}`}>
        <img src={withArea(img.url)} alt="" loading="lazy" />
        <span className="eg-zoom"><Expand size={14} /></span>
      </button>)}
    </div>}
    {audio.map(a => <div className="eg-media" key={a.id}><span className="eg-icon"><Mic size={16} /></span><div><strong>Voice note</strong><audio controls preload="metadata" src={withArea(a.url)} /></div></div>)}
    {video.map(v => <div className="eg-media eg-video" key={v.id}><span className="eg-label"><Video size={14} /> Video</span><video controls playsInline preload="metadata" src={withArea(v.url)} /></div>)}
    {open !== null && <Lightbox items={images.map(x => ({ url: withArea(x.url), name: x.fileName }))} index={open} onIndex={setOpen} onClose={() => setOpen(null)} />}
  </div>
}
