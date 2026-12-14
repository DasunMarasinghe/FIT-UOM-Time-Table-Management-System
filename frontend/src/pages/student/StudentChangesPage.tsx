import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchMyTimetable } from '../../services/meService'
import type { ChangeType, MyClass, MyTimetable } from '../../services/meService'
import { changeText, classPlace, classTime, statusLabel } from '../lecturer/classText'
import { addDays, mondayOf, shortDate, sriLankaToday } from './studentDates'
import './StudentPages.css'

const changeLabels: Record<ChangeType, string> = {
  CANCEL: 'Cancelled',
  RESCHEDULE: 'Rescheduled',
  RELOCATE: 'Hall changed',
}

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; week: MyTimetable }

/** Screen 26: the changes to the student's batch this week: cancelled, moved or in another hall. */
export default function StudentChangesPage() {
  const { token } = useAuth()
  const thisMonday = mondayOf(sriLankaToday())
  const [monday, setMonday] = useState(thisMonday)
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let stopped = false
    fetchMyTimetable(token, monday)
      .then((week) => {
        if (!stopped) setState({ status: 'ready', week })
      })
      .catch((e: Error) => {
        if (!stopped) setState({ status: 'error', message: e.message })
      })
    return () => {
      stopped = true
    }
  }, [token, monday])

  function show(next: string) {
    setState({ status: 'loading' })
    setMonday(next)
  }

  // Classes now on this week with a recorded change, then classes that moved away to another week.
  const changed: MyClass[] =
    state.status === 'ready'
      ? [...state.week.days.flatMap((d) => d.classes).filter((c) => c.change !== null), ...state.week.movedAway]
      : []

  return (
    <>
      <PageHeader title="Session Changes" subtitle="Cancelled, moved and relocated classes for your batch" />

      <div className="page-body student-page">
        <div className="student-card student-section" aria-label="Week">
          <p aria-live="polite">
            Week of {shortDate(monday)}
          </p>
          <button type="button" aria-label="Previous week" onClick={() => show(addDays(monday, -7))}>
            ‹
          </button>
          <button type="button" disabled={monday === thisMonday} onClick={() => show(thisMonday)}>
            This week
          </button>
          <button type="button" aria-label="Next week" onClick={() => show(addDays(monday, 7))}>
            ›
          </button>
        </div>

        {state.status === 'loading' && <p role="status">Loading changes…</p>}
        {state.status === 'error' && (
          <p role="alert" className="student-error">
            {state.message}
          </p>
        )}

        {state.status === 'ready' && (
          <section className="student-card student-section" aria-label="Changes">
            {changed.length === 0 ? (
              <p className="student-empty">No classes were changed this week.</p>
            ) : (
              <ul className="student-notices">
                {changed.map((c) => (
                  <li key={`${c.occurrenceId}-${c.date}`}>
                    <p className="student-notice-title">
                      {c.subjectCode} · {c.subjectName}
                      {c.change && <span className="student-badge">{changeLabels[c.change.type]}</span>}
                    </p>
                    <p>
                      {shortDate(c.date)}, {classTime(c)} · {classPlace(c)} · {statusLabel(c)}
                    </p>
                    {changeText(c) && <p>{changeText(c)}</p>}
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}
      </div>
    </>
  )
}
