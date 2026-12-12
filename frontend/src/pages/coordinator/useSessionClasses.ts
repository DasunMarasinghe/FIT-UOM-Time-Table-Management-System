import { useEffect, useState } from 'react'
import { listClasses } from '../../services/allocationService'
import type { ClassOccurrence } from '../../services/allocationService'
import type { Semester } from '../../services/timetableService'
import { addDays, hhmm, shortDate, sriLankaToday } from '../student/studentDates'

interface Loaded {
  key: string
  classes: ClassOccurrence[]
  error: string | null
}

/** "Mon · 14 Dec 2026 · 08:15–10:15 · Lecture Hall 01" */
export function classDateLabel(c: ClassOccurrence) {
  const weekday = new Date(`${c.date}T00:00:00Z`).toLocaleDateString('en-GB', { timeZone: 'UTC', weekday: 'short' })
  return `${weekday} · ${shortDate(c.date)} · ${hhmm(c.startTime)}–${hhmm(c.endTime)} · ${c.isOnline ? 'Online' : c.hallName}`
}

/**
 * The classes of one weekly session that are still to come and not cancelled or moved: the
 * ones a coordinator can still reschedule, relocate or cancel. The classes API takes at most
 * 62 days at a time, so the rest of the semester is asked for in parts.
 * Pass no sessionId to load nothing.
 */
export default function useSessionClasses(token: string, semester: Semester, sessionId?: string) {
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const today = sriLankaToday()
  const from = today > semester.startDate ? today : semester.startDate
  const key = `${semester.id}|${sessionId ?? ''}|${from}`

  useEffect(() => {
    if (!sessionId) return
    let cancelled = false

    const parts: [string, string][] = []
    for (let start = from; start <= semester.endDate; start = addDays(start, 62)) {
      const end = addDays(start, 61)
      parts.push([start, end < semester.endDate ? end : semester.endDate])
    }

    Promise.all(parts.map(([start, end]) => listClasses(token, start, end, semester.id)))
      .then((found) => {
        if (cancelled) return
        const classes = found
          .flat()
          .filter((c) => c.sessionId === sessionId && c.status === 'SCHEDULED')
          .sort((a, b) => a.date.localeCompare(b.date) || a.startTime.localeCompare(b.startTime))
        setLoaded({ key, classes, error: null })
      })
      .catch((e: Error) => {
        if (!cancelled) setLoaded({ key, classes: [], error: e.message })
      })

    return () => {
      cancelled = true
    }
  }, [token, semester.id, semester.endDate, sessionId, from, key])

  const current = loaded?.key === key ? loaded : null
  return { classes: current?.classes ?? [], loading: Boolean(sessionId) && !current, error: current?.error ?? null }
}
