import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchStudentClasses } from '../../services/studentService'
import type { StudentClass } from '../../services/studentService'
import ClassTable from './ClassTable'
import {
  addDays,
  longDay,
  mondayOf,
  shortDate,
  sriLankaToday,
  weekDates,
} from './studentDates'
import './StudentPages.css'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; classes: StudentClass[] }

export default function StudentTimetablePage() {
  const { token } = useAuth()
  const thisMonday = mondayOf(sriLankaToday())
  const [monday, setMonday] = useState(thisMonday)
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let cancelled = false

    fetchStudentClasses(token, monday, addDays(monday, 6))
      .then((classes) => {
        if (!cancelled) setState({ status: 'ready', classes })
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

  const days =
    state.status === 'ready'
      ? weekDates(monday)
          .map((date) => ({ date, classes: state.classes.filter((c) => c.date === date) }))
          .filter((day) => day.classes.length > 0)
      : []

  return (
    <>
      <PageHeader title="My Timetable" subtitle="Your batch's classes, week by week" />

      <div className="page-body student-page">
        <div className="student-week-bar">
          <h2 className="student-card-title" aria-live="polite">
            Week of {shortDate(monday)}
          </h2>
          <div className="student-week-buttons">
            <button type="button" onClick={() => showWeek(addDays(monday, -7))}>
              Previous week
            </button>
            <button
              type="button"
              onClick={() => showWeek(thisMonday)}
              disabled={monday === thisMonday}
            >
              This week
            </button>
            <button type="button" onClick={() => showWeek(addDays(monday, 7))}>
              Next week
            </button>
          </div>
        </div>

        {state.status === 'loading' && <p role="status">Loading classes…</p>}

        {state.status === 'error' && (
          <p role="alert" className="student-error">
            {state.message}
          </p>
        )}

        {state.status === 'ready' && days.length === 0 && (
          <section className="student-card student-section">
            <p className="student-empty">No classes this week.</p>
          </section>
        )}

        {days.map((day) => (
          <section
            key={day.date}
            className="student-card student-section"
            aria-label={longDay(day.date)}
          >
            <h3 className="student-day-title">{longDay(day.date)}</h3>
            <ClassTable classes={day.classes} label={`Classes on ${longDay(day.date)}`} />
          </section>
        ))}
      </div>
    </>
  )
}
