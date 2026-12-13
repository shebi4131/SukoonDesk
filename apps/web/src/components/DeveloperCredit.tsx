const developer = { name: 'Shoaib Ahmed', url: 'https://www.linkedin.com/in/shoaib-ahmed-abc786/' }

/** "Developed by" credit linking to the developer's LinkedIn profile (opens in a new tab). */
export function DeveloperCredit({ period = false }: { period?: boolean }) {
  return <span className="dev-credit" translate="no">Developed by <a href={developer.url} target="_blank" rel="noopener noreferrer">{developer.name}</a>{period ? '.' : ''}</span>
}
