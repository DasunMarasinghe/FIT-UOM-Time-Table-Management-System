import { useEffect, useMemo, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchMyTimetable } from '../../services/meService'
import type { MyClass, MyTimetable } from '../../services/meService'
import { classType } from '../lecturer/classText'
import { addDays, hhmm, longDay, mondayOf, shortDate, sriLankaTimeNow, sriLankaToday } from '../student/studentDates'
import ConfirmRelocationDialog from './ConfirmRelocationDialog'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './HallsPages.css'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; week: MyTimetable }

/** "7–11 Dec 2026", or "28 Dec 2026 – 1 Jan 2027" across a month. */
function weekRange(monday: string) {
  const friday = addDays(monday, 4)
  return monday.slice(0, 7) === friday.slice(0, 7)
    ? `${Number(monday.slice(8, 10))}–${shortDate(friday)}`
    : `${shortDate(monday)} – ${shortDate(friday)}`
}

/** Screen 32: move one class out of a hall into a free one, with the best-fit halls suggested. */
export default function RelocationAssistantPage() {
  const { token } = useAuth()
  const thisMonday = mondayOf(sriLankaToday())
  const [monday, setMonday] = useState(thisMonday)
  const [state, setState] = useState<State>({ status: 'loading' })
  const [hall, setHall] = useState('')
  const [moving, setMoving] = useState<MyClass | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    fetchMyTimetable(token, monday, true)
      .then((week) => {
        if (!cancelled) setState({ status: 'ready', week })
      })
      .catch((e: Error) => {
        if (!cancelled) setState({ status: 'error', message: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token, monday, reload])

  function showWeek(next: string) {
    setState({ status: 'loading' })
    setMonday(next)
  }

  // Classes that can still move: not cancelled, and not yet started.
  const movable = useMemo(() => {
    if (state.status !== 'ready') return []
    const today = sriLankaToday()
    const now = sriLankaTimeNow()
    return state.week.days
      .flatMap((d) => d.classes)
      .filter((c) => c.status !== 'CANCELLED' && (c.date > today || (c.date === today && c.startTime > now)))
  }, [state])

  const hallNames = [...new Set(movable.map((c) => c.hallName))].sort()
  const shown = movable.filter((c) => !hall || c.hallName === hall)
  const notManager = state.status === 'ready' && state.week.view === 'NONE'

  return (
    <>
      <PageHeader title="Hall Relocation Assistant" subtitle="Move a class to another hall at the same time" />

      <div className="page-body coord-page">
        <section className="coord-card filter-row" aria-label="Relocation filters">
          <div className="filter-box filter-box-week">
            <span>
              <span className="filter-box-label">Week</span>
              <span aria-live="polite">{weekRange(monday)}</span>
            </span>
            <span className="filter-box-buttons">
              <button type="button" className="coord-button" aria-label="Previous week" onClick={() => showWeek(addDays(monday, -7))}>
                ‹
              </button>
              <button type="button" className="coord-button" disabled={monday === thisMonday} onClick={() => showWeek(thisMonday)}>
                This week
              </button>
              <button type="button" className="coord-button" aria-label="Next week" onClick={() => showWeek(addDays(monday, 7))}>
                ›
              </button>
            </span>
          </div>
          <label className="filter-box">
            <span className="filter-box-label">Hall</span>
            <select className="filter-box-select" value={hall} onChange={(e) => setHall(e.target.value)}>
              <option value="">All halls</option>
              {hallNames.map((name) => (
                <option key={name} value={name}>
                  {name}
                </option>
              ))}
            </select>
          </label>
        </section>

        {state.status === 'loading' && <p role="status">Loading classes…</p>}
        {state.status === 'error' && (
          <p role="alert" className="coord-error">
            {state.message}
          </p>
        )}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {notManager && (
          <section className="coord-card" aria-label="No halls">
            <h2 className="coord-card-title">You do not manage any hall yet</h2>
            <p className="coord-muted">
              Classes appear here once the administrator makes you the manager of a building in Halls &amp;
              Buildings. Please contact the administrator.
            </p>
          </section>
        )}

        {state.status === 'ready' && !notManager && (
          <section className="coord-card" aria-labelledby="relocate-title">
            <h2 id="relocate-title" className="coord-card-title coord-card-head">
              Classes that can move
            </h2>
            {shown.length === 0 ? (
              <p className="coord-muted">No upcoming class in this week.</p>
            ) : (
              <div className="coord-table-wrapper">
                <table className="coord-table coord-table-figma" aria-label="Classes that can move">
                  <thead>
                    <tr>
                      <th scope="col">Date</th>
                      <th scope="col">Time</th>
                      <th scope="col">Session</th>
                      <th scope="col">Lecturer</th>
                      <th scope="col">Hall</th>
                      <th scope="col">Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {shown.map((c) => (
                      <tr key={c.occurrenceId}>
                        <td>{longDay(c.date)}</td>
                        <td>
                          {hhmm(c.startTime)}–{hhmm(c.endTime)}
                        </td>
                        <td>
                          {c.subjectCode} · {c.batchName}
                          <br />
                          <span className="coord-muted">{classType(c)}</span>
                        </td>
                        <td>{c.lecturerName}</td>
                        <td>{c.hallName}</td>
                        <td>
                          <button
                            type="button"
                            className="coord-link-button"
                            aria-label={`Relocate ${c.subjectCode} on ${shortDate(c.date)}, ${hhmm(c.startTime)}`}
                            onClick={() => {
                              setMessage(null)
                              setMoving(c)
                            }}
                          >
                            Find a hall
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        )}
      </div>

      {moving && token && (
        <ConfirmRelocationDialog
          token={token}
          cls={moving}
          onClose={() => setMoving(null)}
          onDone={(done) => {
            setMoving(null)
            setMessage(done)
            setReload((n) => n + 1)
          }}
        />
      )}
    </>
  )
}
