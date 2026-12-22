import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchHallDashboard } from '../../services/hallDashboardService'
import type { DisplacedSessions, HallDashboard } from '../../services/hallDashboardService'
import { hhmm, mondayOf, shortDate, sriLankaTimeNow, sriLankaToday } from '../student/studentDates'
import RelocationDialog from './RelocationDialog'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

const day = (instant: string) => shortDate(sriLankaToday(new Date(instant)))
const clock = (instant: string) => hhmm(sriLankaTimeNow(new Date(instant)))

/** Screen 22: the manager's halls, their status today, and classes caught by maintenance. */
export default function HallManagerDashboardPage() {
  const { token } = useAuth()
  const [data, setData] = useState<HallDashboard | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [moving, setMoving] = useState<DisplacedSessions | null>(null)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    if (!token) return
    let stopped = false
    fetchHallDashboard(token)
      .then((found) => {
        if (!stopped) setData(found)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, reload])

  const stats = data
    ? [
        { label: 'Managed halls', value: data.managedHalls },
        { label: 'Available', value: data.availableHalls },
        { label: 'Under maintenance', value: data.underMaintenance },
        { label: "Today's bookings", value: data.todaysBookings },
      ]
    : []

  return (
    <>
      <PageHeader title="Hall Manager Dashboard" subtitle="Availability, maintenance and affected classes" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!data && !error && <p role="status">Loading your halls…</p>}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {data && (
          <>
            <section aria-label="Summary" className="coord-stats">
              {stats.map((s) => (
                <div key={s.label} className="coord-card">
                  <p className="coord-stat-value">{s.value}</p>
                  <p className="coord-stat-label">{s.label}</p>
                </div>
              ))}
            </section>

            <section className="coord-card" aria-labelledby="displaced-title">
              <h2 id="displaced-title" className="coord-card-title">
                Classes affected by maintenance
              </h2>
              {data.displacedSessions.length === 0 ? (
                <p className="coord-muted">No upcoming class is affected.</p>
              ) : (
                <ul className="settings-list">
                  {data.displacedSessions.map((d) => (
                    <li key={d.maintenanceId}>
                      <span>
                        {d.hallName}: {d.classesAffected} class{d.classesAffected === 1 ? '' : 'es'} between{' '}
                        {day(d.startsAt)} and {day(d.endsAt)} ({d.reason})
                      </span>
                      <button
                        type="button"
                        className="coord-button"
                        aria-label={`Review move for ${d.hallName}`}
                        onClick={() => {
                          setMessage(null)
                          setMoving(d)
                        }}
                      >
                        Review move
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section className="coord-card" aria-labelledby="exams-title">
              <h2 id="exams-title" className="coord-card-title">
                Upcoming CA exams
              </h2>
              {data.upcomingExams.length === 0 ? (
                <p className="coord-muted">No CA exam is booked in your halls.</p>
              ) : (
                <ul className="settings-list">
                  {data.upcomingExams.map((e) => (
                    <li key={e.examId}>
                      <span>
                        <strong>
                          {e.subjectCode} · {e.batchName}
                        </strong>{' '}
                        — {day(e.startsAt)}, {clock(e.startsAt)}–{clock(e.endsAt)}
                        <br />
                        <span className="coord-muted">
                          {e.rooms
                            .map((r) => `${r.hallName}: ${r.firstIndex}–${r.lastIndex} (${r.studentCount} students)`)
                            .join(' · ')}
                        </span>
                      </span>
                      <Link
                        to={`/hall/timetable?week=${mondayOf(sriLankaToday(new Date(e.startsAt)))}`}
                        className="coord-button"
                        aria-label={`View ${e.subjectCode} exam on the timetable`}
                      >
                        View on timetable
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section className="coord-card" aria-labelledby="halls-title">
              <h2 id="halls-title" className="coord-card-title">
                My halls
              </h2>
              {data.halls.length === 0 ? (
                <p className="coord-muted">No halls are assigned to you yet.</p>
              ) : (
                <div className="coord-table-wrapper">
                  <table className="coord-table coord-table-figma" aria-label="My halls">
                    <thead>
                      <tr>
                        <th scope="col">Hall</th>
                        <th scope="col">Capacity</th>
                        <th scope="col">Equipment</th>
                        <th scope="col">Status</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.halls.map((h) => (
                        <tr key={h.hallId}>
                          <td>
                            {h.name}
                            <br />
                            <span className="coord-muted">{h.buildingName}</span>
                          </td>
                          <td>{h.capacity}</td>
                          <td>{h.equipment.join(', ') || '—'}</td>
                          <td>
                            {h.status === 'AVAILABLE' ? (
                              <span className="coord-badge coord-badge-ok">Available</span>
                            ) : (
                              <span className="coord-badge coord-badge-warning">
                                Maintenance{h.maintenanceUntil ? ` until ${day(h.maintenanceUntil)}` : ''}
                              </span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          </>
        )}
      </div>

      {moving && token && (
        <RelocationDialog
          token={token}
          closure={moving}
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
