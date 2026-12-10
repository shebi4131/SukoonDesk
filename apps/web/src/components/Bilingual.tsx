import type { ReactNode } from 'react'

/**
 * English with its Urdu (Nastaliq) beside or beneath it. Marked translate="no" so the
 * language switcher does not translate the English half a second time.
 * - stack: Urdu on its own line under the English (headings, paragraphs, buttons)
 * - row: Urdu at the far end of the same line (form labels, short headings)
 */
export function Bi({ en, ur, layout = 'stack', className = '' }: { en: ReactNode; ur: string; layout?: 'stack' | 'row'; className?: string }) {
  return <span className={`bi bi-${layout} ${className}`} translate="no">
    <span className="bi-en">{en}</span>
    <span className="bi-ur" lang="ur" dir="rtl">{ur}</span>
  </span>
}

/** Option text for a native select, which cannot hold styled children. */
export const biOption = (en: string, ur: string) => `${en} · ${ur}`
