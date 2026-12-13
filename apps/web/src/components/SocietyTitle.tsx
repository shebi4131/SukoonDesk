import { useEffect } from 'react'
import { useSociety } from '../lib/society'

/** Browser tab title: the society's own name in single-society mode, SukoonDesk otherwise. */
export function SocietyTitle() {
  const society = useSociety()
  useEffect(() => {
    if (society.isLoading) return
    document.title = society.isSingleSociety ? `${society.name} Complaint Desk` : 'SukoonDesk — Every concern, resolved.'
  }, [society.isLoading, society.isSingleSociety, society.name])
  return null
}
