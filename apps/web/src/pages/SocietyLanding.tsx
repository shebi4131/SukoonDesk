import { ComplaintPolicy } from '../components/ComplaintPolicy'
import { Link } from 'react-router-dom'
import { Check } from 'lucide-react'
import { Brand } from '../components/Brand'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher'
import { useSociety } from '../lib/society'
import { Bi } from '../components/Bilingual'
import { DeveloperCredit } from '../components/DeveloperCredit'

const journey = [
  { name: 'Submitted', nameUr: 'جمع شدہ', note: 'The society office reviews it', noteUr: 'سوسائٹی آفس جائزہ لیتا ہے' },
  { name: 'Approved', nameUr: 'منظور شدہ', note: 'You get the supervisor’s name and phone', noteUr: 'آپ کو سپروائزر کا نام اور فون نمبر ملتا ہے' },
  { name: 'Assigned', nameUr: 'سپرد شدہ', note: 'Your block supervisor takes it on', noteUr: 'آپ کے بلاک کا سپروائزر ذمہ داری لیتا ہے' },
  { name: 'In progress', nameUr: 'کام جاری', note: 'Work is under way', noteUr: 'کام ہو رہا ہے' },
  { name: 'Completed', nameUr: 'مکمل', note: 'Supervisor shares a note or photo', noteUr: 'سپروائزر نوٹ یا تصویر بھیجتا ہے' },
  { name: 'Closed', nameUr: 'بند', note: 'You confirm, or it closes after 24 hours', noteUr: 'آپ تصدیق کریں، ورنہ ۲۴ گھنٹے بعد بند ہو جاتی ہے' },
]

/** Resident-first landing used when the deployment serves a single society. */
export function SocietyLanding() {
  const society = useSociety()
  return <div className="society-landing">
    <header className="society-nav">
      <Brand />
      <nav><LanguageSwitcher variant="nav" /><Link to="/sign-in" className="society-staff-link"><Bi en="Staff sign in" ur="عملہ سائن ان" /></Link></nav>
    </header>
    <main>
      <section className="society-hero">
        <div className="society-hero-copy">
          <h1><Bi en="Report a problem in your block and follow it until it’s fixed." ur="اپنے بلاک کا مسئلہ درج کریں اور حل ہونے تک اس پر نظر رکھیں۔" /></h1>
          <p><Bi className="bi-para" en={`${society.name} residents can register complaints about water, electricity, streets, security and maintenance. The society office reviews each one, then your block supervisor is assigned to it.`} ur={`${society.name} کے رہائشی پانی، بجلی، سڑکوں، سیکیورٹی اور دیکھ بھال سے متعلق شکایات درج کر سکتے ہیں۔ سوسائٹی آفس ہر شکایت کا جائزہ لیتا ہے، پھر آپ کے بلاک کا سپروائزر اس پر کام کرتا ہے۔`} /></p>
          <div className="society-hero-actions">
            <Link to="/public" className="button button-primary button-large"><Bi en="Register a complaint" ur="شکایت درج کریں" /></Link>
            <Link to="/public?tab=mine" className="button button-ghost button-large"><Bi en="Track my complaints" ur="میری شکایات دیکھیں" /></Link>
          </div>
          <p className="society-hero-note"><Bi className="bi-para" en="First time here? Register as a resident with your CNIC, plot and block. The office approves new accounts, usually within an hour." ur="پہلی بار آئے ہیں؟ اپنے شناختی کارڈ، پلاٹ اور بلاک کے ساتھ بطور رہائشی رجسٹر کریں۔ آفس عموماً ایک گھنٹے کے اندر نئے اکاؤنٹ کی منظوری دیتا ہے۔" /></p>
        </div>
        <ol className="society-journey" aria-label="How a complaint moves">
          {journey.map((step, i) => <li key={step.name} className={i === 2 ? 'current' : i < 2 ? 'done' : ''}>
            <span className="journey-dot" aria-hidden="true">{i < 2 ? <Check size={13} strokeWidth={3} /> : i + 1}</span>
            <div><strong><Bi layout="row" en={step.name} ur={step.nameUr} /></strong><small><Bi en={step.note} ur={step.noteUr} /></small></div>
          </li>)}
        </ol>
      </section>
      {society.policy.length > 0 && <div className="society-policy"><ComplaintPolicy rules={society.policy} urdu={society.policyUrdu} tone="dark" /></div>}
    </main>
    <footer className="society-footer"><span>© {society.name}</span><span><Link to="/terms">Terms</Link><Link to="/privacy">Privacy</Link><DeveloperCredit /></span></footer>
  </div>
}
