import { useRef, useState } from 'react'
import { Check, ChevronDown, Languages } from 'lucide-react'
import { supportedLanguages, useI18n, languageSwitchEnabled } from './I18nProvider'
import { useDismiss } from '../lib/useDismiss'

/** Inline language picker for headers and nav bars. The menu opens downward and closes on outside click. */
export function LanguageSwitcher(props: { variant?: 'header' | 'nav' }) {
  return languageSwitchEnabled ? <LanguageMenu {...props} /> : null
}

function LanguageMenu({ variant = 'header' }: { variant?: 'header' | 'nav' }) {
  const { language, setLanguage, t } = useI18n()
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useDismiss(ref, open, () => setOpen(false))
  const selected = supportedLanguages.find(item => item.code === language)!
  return <div className={`language-switcher language-${variant}`} ref={ref}>
    <button type="button" className="language-trigger" onClick={() => setOpen(value => !value)} aria-expanded={open} aria-haspopup="menu" aria-label={t('Choose language')}>
      <Languages size={16} aria-hidden="true" /><b>{selected.code === 'ur' ? 'اردو' : 'EN'}</b><ChevronDown size={14} className={open ? 'open' : ''} />
    </button>
    {open && <div className="language-menu" role="menu" aria-label={t('Choose language')}>
      {supportedLanguages.map(item => <button key={item.code} type="button" className={item.code === language ? 'selected' : ''} onClick={() => { setLanguage(item.code); setOpen(false) }} role="menuitemradio" aria-checked={item.code === language}>
        <span className="language-flag" aria-hidden="true">{item.flag}</span><span><b>{item.nativeLabel}</b><small>{item.label}</small></span>{item.code === language && <Check size={16} />}
      </button>)}
    </div>}
  </div>
}
