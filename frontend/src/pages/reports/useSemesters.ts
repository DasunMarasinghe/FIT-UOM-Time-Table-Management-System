import { useEffect, useState } from 'react'
import { listSemesters } from '../../services/timetableService'
import type { Semester } from '../../services/timetableService'

/** Every semester, ACTIVE first; null while loading. */
export function useSemesters(token: string | null) {
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listSemesters(token)
      .then((found) => {
        if (!cancelled) setSemesters(found)
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token])

  return { semesters, error }
}

/** "42%", or a dash when there is nothing to measure. */
export const percent = (value: number | null) => (value === null ? '—' : `${value}%`)

/** 12 -> "12 h", 12.5 -> "12.5 h" */
export const hours = (value: number) =>
  `${Number.isInteger(value) ? value : value.toFixed(1)} h`
