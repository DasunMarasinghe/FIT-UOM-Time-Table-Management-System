import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { ApiError } from '../../services/apiClient'
import { fetchLecturerDashboard, fetchMyTimetable } from '../../services/meService'
import type { MyClass, PersonalDashboard } from '../../services/meService'
import { addDays, mondayOf, shortDate, sriLankaTimeNow } from '../student/studentDates'
import NotLinkedNotice from './NotLinkedNotice'
import { changeText, classPlace, classTime, classType } from './classText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

type State =
  | { status: 'loading' }
  | { status: 'not-linked' }
  | { status: 'error'; message: string }
  | { status: 'ready'; dashboard: PersonalDashboard; upcoming: MyClass[] }

/** How many upcoming classes the dashboard lists. */
const UPCOMING = 6

/** Screen 18: the lecturer's home page. */
export default function LecturerDashboardPage() {
  const { token } = useAuth()
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let cancelled = false

    async function load(t: string) {
      const dashboard = await fetchLecturerDashboard(t)
      // This week and next, so "upcoming" still has classes late in the week.
      const monday = mondayOf(dashboard.today)
      const weeks = await Promise.all([
        fetchMyTimetable(t, monday),
        fetchMyTimetable(t, addDays(monday, 7)),
      ])
      const now = sriLankaTimeNow()
      const upcoming = weeks
        .flatMap((w) => w.days.flatMap((d) => d.classes))
        .filter(
          (c) =>
            c.status !== 'CANCELLED' &&
            (c.date > dashboard.today || (c.date === dashboard.today && c.endTime > now)),
        )
        .sort((a, b) => (a.date + a.startTime).localeCompare(b.date + b.startTime))
        .slice(0, UPCOMING)
      return { dashboard, upcoming }
    }

    load(token)
      .then((data) => {
        if (!cancelled) setState({ status: 'ready', ...data })
      })
      .catch((error: Error) => {
        if (cancelled) return
        if (error instanceof ApiError && error.code === 'NOT_A_LECTURER') {
          setState({ status: 'not-linked' })
        } else {
          setState({ status: 'error', message: error.message })
        }
      })

    return () => {
      cancelled = true
    }
  }, [token])

  return (
    <>
      <PageHeader
        title="Lecturer Dashboard"
        subtitle="Your upcoming classes, teaching load and class requests"
      />

      <div className="page-body coord-page">
        {state.status === 'loading' && <p role="status">Loading your dashboard…</p>}
        {state.status === 'not-linked' && <NotLinkedNotice />}
        {state.status === 'error' && (
          <p role="alert" className="coord-error">
            {state.message}
          </p>
        )}
        {state.status === 'ready' && <Content {...state} />}
      </div>
    </>
  )
}

function Content({ dashboard, upcoming }: { dashboard: PersonalDashboard; upcoming: MyClass[] }) {
  const today = dashboard.todayClasses.filter((c) => c.status !== 'CANCELLED')
  const hours = Number.isInteger(dashboard.hoursThisWeek)
    ? dashboard.hoursThisWeek
    : dashboard.hoursThisWeek.toFixed(1)

  const stats = [
    { label: 'Classes today', value: String(today.length) },
    { label: 'Weekly teaching load', value: `${hours} h` },
    { label: 'Pending requests', value: String(dashboard.pendingRequests) },
  ]

  return (
    <>
      <section aria-label="Summary" className="coord-stats coord-stats-3">
        {stats.map((s) => (
          <article key={s.label} className="coord-card">
            <p className="coord-stat-value">{s.value}</p>
            <p className="coord-stat-label">{s.label}</p>
          </article>
        ))}
      </section>

      {dashboard.requestsNeedingNewTime > 0 && (
        <p className="coord-warning-box">
          {dashboard.requestsNeedingNewTime === 1
            ? '1 of your class requests needs a new time.'
            : `${dashboard.requestsNeedingNewTime} of your class requests need a new time.`}
        </p>
      )}

      <section className="coord-card" aria-labelledby="upcoming-title">
        <div className="page-section-head">
          <h2 id="upcoming-title" className="coord-card-title">
            Upcoming teaching sessions
          </h2>
          <Link to="/lecturer/timetable" className="coord-link">
            View my timetable
          </Link>
        </div>

        {upcoming.length === 0 ? (
          <p className="coord-muted">No classes in the next two weeks.</p>
        ) : (
          <div className="coord-table-wrapper">
            <table className="coord-table" aria-label="Upcoming teaching sessions">
              <thead>
                <tr>
                  <th scope="col">Subject / Batch</th>
                  <th scope="col">Date</th>
                  <th scope="col">Time</th>
                  <th scope="col">Type</th>
                  <th scope="col">Hall</th>
                  <th scope="col">Action</th>
                </tr>
              </thead>
              <tbody>
                {upcoming.map((c) => (
                  <tr key={c.occurrenceId}>
                    <td>
                      <strong>{c.subjectCode}</strong> · {c.batchName}
                    </td>
                    <td>{c.date === dashboard.today ? 'Today' : shortDate(c.date)}</td>
                    <td>{classTime(c)}</td>
                    <td>{classType(c)}</td>
                    <td>{classPlace(c)}</td>
                    <td>
                      <Link
                        to={`/lecturer/timetable?week=${mondayOf(c.date)}`}
                        className="coord-link"
                        aria-label={`View session ${c.subjectCode} on ${shortDate(c.date)}`}
                      >
                        View session
                      </Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section className="coord-card" aria-labelledby="changes-title">
        <h2 id="changes-title" className="coord-card-title page-section-head">
          Session changes
        </h2>
        <p className="coord-muted" style={{ marginBottom: 10 }}>
          Changes to your classes this week. Affected students receive the approved timetable update.
        </p>
        {dashboard.changesThisWeek.length === 0 ? (
          <p className="coord-muted">None of your classes changed this week.</p>
        ) : (
          <ul className="coord-slots">
            {dashboard.changesThisWeek.map((c) => (
              <li key={c.occurrenceId} className="coord-slot">
                <span>
                  <strong>{c.subjectCode}</strong> · {c.batchName} · {shortDate(c.date)},{' '}
                  {classTime(c)}
                </span>
                <span className="coord-muted">{changeText(c) ?? 'Changed'}</span>
              </li>
            ))}
          </ul>
        )}
      </section>
    </>
  )
}
