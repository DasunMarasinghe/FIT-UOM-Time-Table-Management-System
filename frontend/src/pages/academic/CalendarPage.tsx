import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  formatDate,
  listAcademicSemesters,
  listCalendarEvents,
  listTeachingWeeks,
  semesterName,
} from '../../services/academicService'
import type { CalendarEvent, Semester } from '../../services/academicService'
import CalendarEventDialog from './CalendarEventDialog'
import SavedDialog from './SavedDialog'
import type { SavedResult } from './SavedDialog'
import SemesterDialog from './SemesterDialog'
import { eventTypeLabels, statusLabels, weekPatternLabels } from './academicText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './AcademicPages.css'

interface Data {
  key: string
  semesters: Semester[]
  /** Teaching weeks of the active semester; null when no semester is active. */
  teachingWeeks: number | null
}

interface Events {
  key: string
  items: CalendarEvent[]
}

type DialogState =
  | { kind: 'semester'; semester?: Semester }
  | { kind: 'event'; semester: Semester; event?: CalendarEvent }
  | null

/**
 * Figma 16 "Academic Calendar": the semesters with their dates, week pattern and status, and
 * each semester's non-teaching dates (holidays, exam and study weeks).
 */
export default function CalendarPage() {
  const { token } = useAuth()
  const [data, setData] = useState<Data | null>(null)
  const [events, setEvents] = useState<Events | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [chosen, setChosen] = useState<string | null>(null)
  const [dialog, setDialog] = useState<DialogState>(null)
  const [saved, setSaved] = useState<SavedResult | null>(null)

  const key = String(reload)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listAcademicSemesters(token)
      .then(async (semesters) => {
        const active = semesters.find((s) => s.status === 'ACTIVE')
        const weeks = active ? (await listTeachingWeeks(token, active.id)).length : null
        if (!cancelled) setData({ key, semesters, teachingWeeks: weeks })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, key])

  const semesters = data?.semesters ?? []
  const active = semesters.find((s) => s.status === 'ACTIVE')
  // The non-teaching dates card shows the chosen semester, else the active one, else the newest.
  const shownSemester = semesters.find((s) => s.id === chosen) ?? active ?? semesters[0]
  const eventsKey = `${shownSemester?.id ?? ''}|${reload}`

  useEffect(() => {
    if (!token || !shownSemester) return
    let cancelled = false
    listCalendarEvents(token, shownSemester.id)
      .then((items) => {
        if (!cancelled) setEvents({ key: eventsKey, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, shownSemester, eventsKey])

  const shownEvents = events?.key === eventsKey ? events.items : null
  const canEditEvents = shownSemester !== undefined && shownSemester.status !== 'CLOSED'

  function done(result: SavedResult) {
    setDialog(null)
    setSaved(result)
    setReload((n) => n + 1)
  }

  const semestersPage = usePagedRows(semesters, (row) => row.id)
  const shownEventsPage = usePagedRows(shownEvents, (row) => row.id)

  return (
    <>
      <PageHeader title="Academic Calendar" subtitle="Manage semesters, academic weeks and teaching dates" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        {data && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            <div className="coord-card">
              <p className="coord-stat-value">{active?.academicYear ?? '—'}</p>
              <p className="coord-stat-label">Academic year</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{active ? `Semester ${active.number}` : 'None'}</p>
              <p className="coord-stat-label">Active semester</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{data.teachingWeeks ?? '—'}</p>
              <p className="coord-stat-label">Teaching weeks</p>
            </div>
          </section>
        )}

        <section className="coord-card" aria-labelledby="semesters-title">
          <div className="coord-card-head">
            <h2 id="semesters-title" className="coord-card-title">
              Semesters and week patterns
            </h2>
            <div className="acad-head-actions">
              <Link className="coord-link" to="/coordinator/rollover">
                Semester rollover →
              </Link>
              <button
                type="button"
                className="coord-button-primary acad-add-button"
                onClick={() => setDialog({ kind: 'semester' })}
              >
                + Add Semester
              </button>
            </div>
          </div>

          {!data && !error && <p role="status">Loading semesters…</p>}
          {data?.semesters.length === 0 && <p className="coord-muted">There are no semesters yet.</p>}

          {semesters.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma acad-table" aria-label="Semesters">
                <thead>
                  <tr>
                    <th scope="col">Semester</th>
                    <th scope="col">Start date</th>
                    <th scope="col">End date</th>
                    <th scope="col">Week pattern</th>
                    <th scope="col">Status</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {semestersPage.rows.map((s) => (
                    <tr key={s.id}>
                      <td>{semesterName(s)}</td>
                      <td>{formatDate(s.startDate)}</td>
                      <td>{formatDate(s.endDate)}</td>
                      <td>{weekPatternLabels[s.weekPattern]} · Mon–Fri</td>
                      <td>
                        <span className={`acad-status acad-semester-${s.status.toLowerCase()}`}>
                          {statusLabels[s.status]}
                        </span>
                      </td>
                      <td>
                        <button
                          type="button"
                          className="coord-link-button acad-row-action"
                          aria-label={`${s.status === 'CLOSED' ? 'View' : 'Edit'} ${semesterName(s)}`}
                          onClick={() => setDialog({ kind: 'semester', semester: s })}
                        >
                          {s.status === 'CLOSED' ? 'View' : 'Edit'}
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <Pagination label="Semesters pages" {...semestersPage.pagination} />
            </div>
          )}
        </section>

        <section className="coord-card" aria-labelledby="dates-title">
          <div className="coord-card-head">
            <h2 id="dates-title" className="acad-related-title">
              Non-teaching dates
            </h2>
            {canEditEvents && (
              <button
                type="button"
                className="coord-button-primary acad-add-button"
                onClick={() => setDialog({ kind: 'event', semester: shownSemester })}
              >
                + Add Date
              </button>
            )}
          </div>
          <p className="coord-muted">
            Holiday and non-teaching date records must be applied when scheduling recurring sessions.
            No classes are planned on these dates.
          </p>

          {semesters.length > 0 && (
            <div className="filter-row acad-filters acad-filters-top">
              <select
                aria-label="Semester for non-teaching dates"
                value={shownSemester?.id ?? ''}
                onChange={(e) => setChosen(e.target.value)}
              >
                {semesters.map((s) => (
                  <option key={s.id} value={s.id}>
                    {semesterName(s)} ({statusLabels[s.status].toLowerCase()})
                  </option>
                ))}
              </select>
            </div>
          )}

          {shownSemester && !shownEvents && !error && <p role="status">Loading dates…</p>}
          {shownEvents?.length === 0 && (
            <p className="coord-muted">No non-teaching dates in {semesterName(shownSemester!)}.</p>
          )}

          {shownEvents && shownEvents.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma acad-table" aria-label="Non-teaching dates">
                <thead>
                  <tr>
                    <th scope="col">Name</th>
                    <th scope="col">Type</th>
                    <th scope="col">From</th>
                    <th scope="col">To</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shownEventsPage.rows.map((ev) => (
                    <tr key={ev.id}>
                      <td>{ev.name}</td>
                      <td>{eventTypeLabels[ev.type]}</td>
                      <td>{formatDate(ev.startsOn)}</td>
                      <td>{ev.endsOn === ev.startsOn ? '—' : formatDate(ev.endsOn)}</td>
                      <td>
                        {canEditEvents && (
                          <button
                            type="button"
                            className="coord-link-button acad-row-action"
                            aria-label={`Edit ${ev.name}`}
                            onClick={() => setDialog({ kind: 'event', semester: shownSemester, event: ev })}
                          >
                            Edit
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <Pagination label="Non-teaching dates pages" {...shownEventsPage.pagination} />
            </div>
          )}
        </section>
      </div>

      {token && dialog?.kind === 'semester' && (
        <SemesterDialog token={token} semester={dialog.semester} onDone={done} onClose={() => setDialog(null)} />
      )}
      {token && dialog?.kind === 'event' && (
        <CalendarEventDialog
          token={token}
          semester={dialog.semester}
          event={dialog.event}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
      {saved && <SavedDialog result={saved} onClose={() => setSaved(null)} />}
    </>
  )
}
