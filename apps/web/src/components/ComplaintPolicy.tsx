/** The society's complaint rules as a plain list. */
export function ComplaintPolicy({ rules }: { rules: string[] }) {
  if (!rules.length) return null
  return <div className="complaint-policy">
    <strong>Complaint rules</strong>
    <ul>{rules.map(rule => <li key={rule}>{rule}</li>)}</ul>
    <p>Complaints that break these rules are declined. Serious or repeated violations suspend the account for one week.</p>
  </div>
}
