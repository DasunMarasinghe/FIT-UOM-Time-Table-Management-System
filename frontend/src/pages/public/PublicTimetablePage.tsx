import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { fetchPublicTimetable } from '../../services/publicService'
import type { PublicClass, PublicTimetable } from '../../services/publicService'
import { addDays, hhmm, longDay, sriLankaToday } from '../student/studentDates'
import './PublicTimetablePage.css'

const REFRESH_MS = 60_000

const typeLabels: Record<PublicClass['sessionType'], string> = {
  LECTURE: 'Lecture',
  LAB: 'Lab',
  TUTORIAL: 'Tutorial',
}

const statusLabels: Record<PublicClass['status'], string> = {
  SCHEDULED: 'Scheduled',
  CANCELLED: 'Cancelled',
  MOVED: 'Moved',
}

interface Loaded {
  date: string
  data: PublicTimetable
}

/** Screen 33: today's classes for anyone, without signing in. It refreshes every minute. */
export default function PublicTimetablePage() {
  const [date, setDate] = useState(() => sriLankaToday())
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [batch, setBatch] = useState('')

  useEffect(() => {
    let stopped = false
    const load = () =>
      fetchPublicTimetable(date)
        .then((data) => {
          if (stopped) return
          setLoaded({ date, data })
          setError(null)
        })
        .catch((e: Error) => {
          if (!stopped) setError(e.message)
        })
    void load()
    const timer = setInterval(() => void load(), REFRESH_MS)
    return () => {
      stopped = true
      clearInterval(timer)
    }
  }, [date])

  const ready = loaded?.date === date ? loaded.data : null
  const batches = [...new Set(ready?.classes.map((c) => c.batchName) ?? [])].sort()
  const shown = (ready?.classes ?? []).filter((c) => !batch || c.batchName === batch)
  const today = sriLankaToday()

  return (
    <main className="public-page">
      <header className="public-head">
        <div>
          <h1>Class Timetable</h1>
          <p className="public-sub">Faculty of Information Technology · University of Moratuwa</p>
        </div>
        <Link to="/login" className="public-signin">
          Sign in
        </Link>
      </header>

      <section className="public-controls" aria-label="Choose a day">
        <button type="button" onClick={() => setDate(addDays(date, -1))} aria-label="Previous day">
          ‹
        </button>
        <h2 aria-live="polite">{longDay(date)}</h2>
        <button type="button" onClick={() => setDate(addDays(date, 1))} aria-label="Next day">
          ›
        </button>
        {date !== today && (
          <button type="button" onClick={() => setDate(today)}>
            Today
          </button>
        )}
        <label>
          <span>Batch</span>
          <select value={batch} onChange={(e) => setBatch(e.target.value)}>
            <option value="">All batches</option>
            {batches.map((b) => (
              <option key={b} value={b}>
                {b}
              </option>
            ))}
          </select>
        </label>
      </section>

      {error && (
        <p role="alert" className="public-error">
          {error}
        </p>
      )}
      {!ready && !error && <p role="status">Loading the timetable…</p>}
      {ready && shown.length === 0 && <p className="public-empty">No classes on this day.</p>}

      {ready && shown.length > 0 && (
        <table className="public-table" aria-label="Classes">
          <thead>
            <tr>
              <th scope="col">Time</th>
              <th scope="col">Subject</th>
              <th scope="col">Batch</th>
              <th scope="col">Type</th>
              <th scope="col">Hall</th>
              <th scope="col">Status</th>
            </tr>
          </thead>
          <tbody>
            {shown.map((c, i) => (
              <tr key={i} className={c.status === 'SCHEDULED' ? undefined : 'public-row-changed'}>
                <td>
                  {hhmm(c.startTime)}–{hhmm(c.endTime)}
                </td>
                <td>
                  {c.subjectCode} · {c.subjectName}
                </td>
                <td>{c.batchName}</td>
                <td>
                  {typeLabels[c.sessionType]}
                  {c.groupNumber !== null ? ` · G${c.groupNumber}` : ''}
                </td>
                <td>{c.isOnline ? 'Online' : c.hallName}</td>
                <td>{statusLabels[c.status]}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {ready && (
        <p className="public-updated">
          Updated{' '}
          {new Date(ready.updatedAt).toLocaleTimeString('en-GB', { timeZone: 'Asia/Colombo', hour: '2-digit', minute: '2-digit' })}
        </p>
      )}
    </main>
  )
}
