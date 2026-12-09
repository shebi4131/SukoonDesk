import { useEffect, useRef } from 'react'
import { createPortal } from 'react-dom'
import { ChevronLeft, ChevronRight, Download, X } from 'lucide-react'

export type LightboxItem = { url: string; name: string }

/** Full-screen photo viewer. Arrow keys move between photos, Escape or a click outside closes it. */
export function Lightbox({ items, index, onIndex, onClose }: { items: LightboxItem[]; index: number; onIndex: (i: number) => void; onClose: () => void }) {
  const closeRef = useRef<HTMLButtonElement>(null)
  const item = items[index]
  const many = items.length > 1
  useEffect(() => {
    closeRef.current?.focus()
    const previous = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    return () => { document.body.style.overflow = previous }
  }, [])
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose()
      if (many && e.key === 'ArrowRight') onIndex((index + 1) % items.length)
      if (many && e.key === 'ArrowLeft') onIndex((index - 1 + items.length) % items.length)
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [index, items.length, many, onClose, onIndex])
  if (!item) return null
  return createPortal(<div className="lb" role="dialog" aria-modal="true" aria-label={`Photo ${index + 1} of ${items.length}`} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
    <header className="lb-bar">
      <span>{many ? `${index + 1} / ${items.length}` : 'Photo'}</span>
      <div>
        <a className="lb-btn" href={item.url} download={item.name} aria-label="Download photo"><Download size={18} /></a>
        <button ref={closeRef} type="button" className="lb-btn" onClick={onClose} aria-label="Close"><X size={20} /></button>
      </div>
    </header>
    <img className="lb-img" src={item.url} alt={item.name} onClick={e => e.stopPropagation()} />
    {many && <>
      <button type="button" className="lb-nav prev" onClick={() => onIndex((index - 1 + items.length) % items.length)} aria-label="Previous photo"><ChevronLeft size={26} /></button>
      <button type="button" className="lb-nav next" onClick={() => onIndex((index + 1) % items.length)} aria-label="Next photo"><ChevronRight size={26} /></button>
      <div className="lb-dots">{items.map((x, i) => <button type="button" key={x.url} className={i === index ? 'on' : ''} onClick={() => onIndex(i)} aria-label={`Photo ${i + 1}`} />)}</div>
    </>}
  </div>, document.body)
}
