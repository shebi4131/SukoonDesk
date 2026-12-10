const NOTE_UR = 'ان قواعد کی خلاف ورزی کرنے والی شکایات مسترد کر دی جاتی ہیں۔ سنگین یا بار بار خلاف ورزی پر اکاؤنٹ ایک ہفتے کے لیے معطل کر دیا جاتا ہے۔'
const NOTE_EN = 'Complaints that break these rules are declined. Serious or repeated violations suspend the account for one week.'

/**
 * The society's complaint rules: each rule in Urdu (Nastaliq) with the English beneath it.
 * When the Urdu list does not line up with the English one, the two are shown as separate lists.
 */
export function ComplaintPolicy({ rules, urdu = [], tone = 'light' }: { rules: string[]; urdu?: string[]; tone?: 'light' | 'dark' }) {
  if (!rules.length) return null
  const paired = urdu.length === rules.length
  return <section className={`complaint-policy cp-${tone}`} aria-label="Complaint rules" translate="no">
    <header>
      <h2 className="cp-ur" lang="ur" dir="rtl">شکایات کے قواعد</h2>
      <p className="cp-en">Complaint rules</p>
    </header>
    {paired
      ? <ul className="cp-list">{rules.map((rule, i) => <li key={rule}>
          <p className="cp-ur" lang="ur" dir="rtl">{urdu[i]}</p>
          <p className="cp-en" lang="en">{rule}</p>
        </li>)}</ul>
      : <>
          {urdu.length > 0 && <ul className="cp-list cp-only-ur" lang="ur" dir="rtl">{urdu.map(rule => <li key={rule}><p className="cp-ur">{rule}</p></li>)}</ul>}
          <ul className="cp-list">{rules.map(rule => <li key={rule}><p className="cp-en">{rule}</p></li>)}</ul>
        </>}
    <footer>
      <p className="cp-ur" lang="ur" dir="rtl">{NOTE_UR}</p>
      <p className="cp-en">{NOTE_EN}</p>
    </footer>
  </section>
}
