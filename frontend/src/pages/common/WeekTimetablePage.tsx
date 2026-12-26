import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchMyTimetable } from '../../services/meService'
import type { MyTimetable } from '../../services/meService'
import { fetchStudentProfile } from '../../services/studentService'
import type { Semester } from '../../services/timetableService'
import { classPlace, classTime, classType } from '../lecturer/classText'
import NotLinkedNotice from '../lecturer/NotLinkedNotice'
import { useSemesters } from '../reports/useSemesters'
import { addDays, mondayOf, shortDate, sriLankaToday } from '../student/studentDates'
import TimetableGrid from './TimetableGrid'
import '../coordinator/CoordinatorPages.css'
import './SharedPages.css'

type Audience = 'LECTURER' | 'STUDENT' | 'HALL'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; week: MyTimetable }

const text = {
  LECTURER: {
    title: 'Lecturer Timetable',
    subtitle: 'Your weekly teaching sessions and assigned locations',
    kind: 'Personal teaching timetable',
    card: 'My weekly timetable',
  },
  STUDENT: {
    title: 'Student Timetable',
    subtitle: 'Your batch timetable and latest approved teaching sessions',
    kind: 'Published timetable',
    card: 'My weekly timetable',
  },
  HALL: {
    title: 'Hall Timetable',
    subtitle: 'Weekly bookings in the halls you manage',
    kind: 'Hall bookings',
    card: 'Weekly hall bookings',
  },
}

/** "7–11 Dec 2026", or "28 Dec 2026 – 1 Jan 2027" across a month. */
function weekRange(monday: string) {
  const friday = addDays(monday, 4)
  return monday.slice(0, 7) === friday.slice(0, 7)
    ? `${Number(monday.slice(8, 10))}–${shortDate(friday)}`
    : `${shortDate(monday)} – ${shortDate(friday)}`
}

function semesterFor(semesters: Semester[] | null, monday: string) {
  if (!semesters) return '…'
  const friday = addDays(monday, 4)
  const s = semesters.find((x) => x.startDate <= friday && x.endDate >= monday)
  return s ? `${s.academicYear} · Semester ${s.number}` : 'No semester this week'
}

/**
 * Screens 19 (lecturer), 25 (student) and 23 (hall manager): the signed-in person's week as a
 * time grid. A hall manager sees the classes in their halls and can look at one hall.
 */
export default function WeekTimetablePage({ audience }: { audience: Audience }) {
  const { token, user } = useAuth()
  const thisMonday = mondayOf(sriLankaToday())
  // ?week=YYYY-MM-DD opens that week, e.g. from "View session" on the dashboard.
  const [params] = useSearchParams()
  const asked = params.get('week')
  const [monday, setMonday] = useState(
    asked && /^\d{4}-\d{2}-\d{2}$/.test(asked) ? mondayOf(asked) : thisMonday,
  )
  const [state, setState] = useState<State>({ status: 'loading' })
  const [batch, setBatch] = useState<string | null>(null)
  const [hall, setHall] = useState('')
  const { semesters } = useSemesters(token)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    fetchMyTimetable(token, monday, audience === 'HALL')
      .then((week) => {
        if (!cancelled) setState({ status: 'ready', week })
      })
      .catch((error: Error) => {
        if (!cancelled) setState({ status: 'error', message: error.message })
      })
    return () => {
      cancelled = true
    }
  }, [token, monday, audience])

  useEffect(() => {
    if (!token || audience !== 'STUDENT') return
    let cancelled = false
    fetchStudentProfile(token)
      .then((p) => {
        if (!cancelled && p.batchName)
          setBatch(p.programmeName ? `${p.batchName} · ${p.programmeName}` : p.batchName)
      })
      .catch(() => {
        /* the batch box just stays blank */
      })
    return () => {
      cancelled = true
    }
  }, [token, audience])

  function showWeek(newMonday: string) {
    setState({ status: 'loading' })
    setMonday(newMonday)
  }

  const t = text[audience]
  const who = audience === 'LECTURER' ? (user?.fullName ?? '') : audience === 'STUDENT' ? (batch ?? '') : ''
  const notLinked = state.status === 'ready' && state.week.view === 'NONE'

  // A hall manager can narrow the week to one hall.
  const weekDays = state.status === 'ready' ? state.week.days : []
  const hallNames = [...new Set(weekDays.flatMap((d) => d.classes.map((c) => c.hallName)))].sort()
  const days =
    audience === 'HALL' && hall
      ? weekDays.map((d) => ({ ...d, classes: d.classes.filter((c) => c.hallName === hall) }))
      : weekDays

  const semesterBox = (
    <div className="filter-box" key="semester">
      <span className="filter-box-label">Semester</span>
      {semesterFor(semesters, monday)}
    </div>
  )
  const weekBox = (
    <div className="filter-box filter-box-week" key="week">
      <span>
        <span className="filter-box-label">Week</span>
        <span aria-live="polite">{weekRange(monday)}</span>
      </span>
      <span className="filter-box-buttons">
        <button type="button" className="coord-button" aria-label="Previous week" onClick={() => showWeek(addDays(monday, -7))}>
          ‹
        </button>
        <button
          type="button"
          className="coord-button"
          onClick={() => showWeek(thisMonday)}
          disabled={monday === thisMonday}
        >
          This week
        </button>
        <button type="button" className="coord-button" aria-label="Next week" onClick={() => showWeek(addDays(monday, 7))}>
          ›
        </button>
      </span>
    </div>
  )
  const whoBox = (
    <div className="filter-box" key="who">
      <span className="filter-box-label">{audience === 'LECTURER' ? 'Lecturer' : 'Batch'}</span>
      {who || '—'}
    </div>
  )
  const hallBox = (
    <label className="filter-box" key="hall">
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
  )

  return (
    <>
      <PageHeader title={t.title} subtitle={t.subtitle} />

      <div className="page-body coord-page">
        <section className="coord-card filter-row" aria-label="Timetable filters">
          {audience === 'LECTURER'
            ? [semesterBox, weekBox, whoBox]
            : audience === 'HALL'
              ? [semesterBox, weekBox, hallBox]
              : [whoBox, weekBox, semesterBox]}
        </section>

        {state.status === 'loading' && <p role="status">Loading classes…</p>}
        {state.status === 'error' && (
          <p role="alert" className="coord-field-error">
            {state.message}
          </p>
        )}

        {notLinked && audience === 'LECTURER' && <NotLinkedNotice />}
        {notLinked && audience === 'HALL' && (
          <section className="coord-card" aria-label="No halls">
            <h2 className="coord-card-title">You do not manage any hall yet</h2>
            <p className="coord-muted">
              Bookings appear here once the administrator makes you the manager of a building in
              Halls &amp; Buildings. Please contact the administrator.
            </p>
          </section>
        )}
        {notLinked && audience === 'STUDENT' && (
          <section className="coord-card" aria-label="Batch not set">
            <h2 className="coord-card-title">Your account is not linked to a batch yet</h2>
            <p className="coord-muted">
              Your timetable appears here once the faculty office places you in a batch. Please
              contact the administrator.
            </p>
          </section>
        )}

        {state.status === 'ready' && !notLinked && (
          <section className="coord-card" aria-labelledby="week-title">
            <div className="page-section-head">
              <div>
                <h2 id="week-title" className="coord-card-title">
                  {t.card}
                </h2>
                <p className="coord-muted">{who ? `${who} · ${t.kind}` : t.kind}</p>
              </div>
              <Link to="/account/calendar" className="coord-button">
                Export to calendar
              </Link>
            </div>

            <TimetableGrid
              // Monday to Friday, plus a weekend day only if it has classes.
              days={days.filter((d, i) => i < 5 || d.classes.length > 0)}
              detail={(c) =>
                audience === 'LECTURER'
                  ? `${classType(c)} · ${c.batchName} · ${classPlace(c)}`
                  : audience === 'HALL'
                    ? `${classPlace(c)} · ${classType(c)} · ${c.batchName} · ${c.lecturerName}`
                    : `${classType(c)} · ${c.lecturerName} · ${classPlace(c)}`
              }
            />

            {days.every((d) => d.classes.length === 0) && (
              <p className="coord-muted" style={{ marginTop: 12 }}>
                No classes this week.
              </p>
            )}
          </section>
        )}

        {state.status === 'ready' && state.week.movedAway.length > 0 && (
          <section className="coord-card" aria-labelledby="moved-away-title">
            <h2 id="moved-away-title" className="coord-card-title page-section-head">
              Moved to another week
            </h2>
            <ul className="coord-slots">
              {state.week.movedAway.map((c) => (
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
      </div>
    </>
  )
}
