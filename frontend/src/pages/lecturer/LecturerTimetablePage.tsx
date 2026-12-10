import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchMyTimetable } from '../../services/meService'
import type { MyClass, MyTimetable } from '../../services/meService'
import { addDays, longDay, mondayOf, shortDate, sriLankaToday } from '../student/studentDates'
import NotLinkedNotice from './NotLinkedNotice'
import { changeText, classPlace, classTime, classType, statusLabel } from './classText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; week: MyTimetable }

/** Screen 19: the lecturer's own classes, Monday to Friday, week by week. */
export default function LecturerTimetablePage() {
  const { token } = useAuth()
  const thisMonday = mondayOf(sriLankaToday())
  const [monday, setMonday] = useState(thisMonday)
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let cancelled = false

    fetchMyTimetable(token, monday)
      .then((week) => {
        if (!cancelled) setState({ status: 'ready', week })
      })
      .catch((error: Error) => {
        if (!cancelled) setState({ status: 'error', message: error.message })
      })

    return () => {
      cancelled = true
    }
  }, [token, monday])

  function showWeek(newMonday: string) {
    setState({ status: 'loading' })
    setMonday(newMonday)
  }

  const notLinked = state.status === 'ready' && state.week.view === 'NONE'

  return (
    <>
      <PageHeader title="My Timetable" subtitle="Your weekly teaching sessions and halls" />

      <div className="page-body coord-page">
        <div className="coord-toolbar">
          <h2 className="coord-card-title" aria-live="polite">
            Week of {shortDate(monday)} – {shortDate(addDays(monday, 4))}
          </h2>
          <div className="coord-actions">
            <button type="button" className="coord-button" onClick={() => showWeek(addDays(monday, -7))}>
              Previous week
            </button>
            <button
              type="button"
              className="coord-button"
              onClick={() => showWeek(thisMonday)}
              disabled={monday === thisMonday}
            >
              This week
            </button>
            <button type="button" className="coord-button" onClick={() => showWeek(addDays(monday, 7))}>
              Next week
            </button>
            <Link to="/account/calendar" className="coord-button-primary">
              Export to calendar
            </Link>
          </div>
        </div>

        {state.status === 'loading' && <p role="status">Loading your classes…</p>}

        {state.status === 'error' && (
          <p role="alert" className="coord-error">
            {state.message}
          </p>
        )}

        {notLinked && <NotLinkedNotice />}

        {state.status === 'ready' && !notLinked && <Week week={state.week} />}
      </div>
    </>
  )
}

function Week({ week }: { week: MyTimetable }) {
  const empty = week.days.every((d) => d.classes.length === 0)

  return (
    <>
      {empty && (
        <section className="coord-card">
          <p className="coord-muted">No classes this week.</p>
        </section>
      )}

      {!empty && (
        <div className="week-grid">
          {week.days.map((day) => (
            <section key={day.date} className="coord-day" aria-label={longDay(day.date)}>
              <h3 className="coord-day-title">
                {/* "Monday 7 December" -> "Monday"; the date sits underneath. */}
                {longDay(day.date).split(/[\s,]/)[0]}
                <span>{shortDate(day.date)}</span>
              </h3>
              {day.classes.length === 0 && <p className="coord-muted">No classes</p>}
              {day.classes.map((c) => (
                <ClassCard key={c.occurrenceId} c={c} />
              ))}
            </section>
          ))}
        </div>
      )}

      {week.movedAway.length > 0 && (
        <section className="coord-card" aria-labelledby="moved-away-title">
          <h2 id="moved-away-title" className="coord-card-title page-section-head">
            Moved to another week
          </h2>
          <ul className="coord-slots">
            {week.movedAway.map((c) => (
              <li key={c.occurrenceId} className="coord-slot">
                <span>
                  <strong>{c.subjectCode}</strong> · {c.batchName}
                </span>
                <span className="coord-muted">
                  Now {shortDate(c.date)}, {classTime(c)} · {classPlace(c)}
                </span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  )
}

function ClassCard({ c }: { c: MyClass }) {
  const typeClass =
    c.sessionType === 'LAB' ? ' coord-session-lab' : c.sessionType === 'TUTORIAL' ? ' coord-session-tutorial' : ''
  const cancelled = c.status === 'CANCELLED'
  const change = changeText(c)

  return (
    <article
      className={`coord-session${typeClass}${cancelled ? ' class-card-cancelled' : ''}`}
      aria-label={`${c.subjectCode} ${classTime(c)}`}
    >
      <p>{classTime(c)}</p>
      <p className="coord-session-title">
        {c.subjectCode} · {c.subjectName}
      </p>
      <p>
        {classType(c)} · {c.batchName}
      </p>
      <p>{classPlace(c)}</p>
      <div className="coord-badges">
        {c.status !== 'SCHEDULED' && (
          <span className={`coord-badge${cancelled ? ' coord-badge-blocking' : ' coord-badge-warning'}`}>
            {statusLabel(c)}
          </span>
        )}
        {c.source !== 'TIMETABLE' && (
          <span className="coord-badge">{c.source.charAt(0) + c.source.slice(1).toLowerCase()} class</span>
        )}
      </div>
      {change && <p className="class-change">{change}</p>}
    </article>
  )
}
