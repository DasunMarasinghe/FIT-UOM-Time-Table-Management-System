import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  fetchStudentClasses,
  fetchStudentProfile,
  fetchUnreadCount,
} from '../../services/studentService'
import type { StudentClass, StudentProfile } from '../../services/studentService'
import ClassTable from './ClassTable'
import {
  addDays,
  hhmm,
  mondayOf,
  shortDate,
  sriLankaTimeNow,
  sriLankaToday,
} from './studentDates'
import './StudentPages.css'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | {
      status: 'ready'
      profile: StudentProfile
      classes: StudentClass[]
      unread: number | null
    }

const isRunning = (c: StudentClass) => c.status !== 'CANCELLED'

export default function StudentDashboardPage() {
  const { token } = useAuth()
  const [state, setState] = useState<State>({ status: 'loading' })

  const today = sriLankaToday()
  const monday = mondayOf(today)
  const sunday = addDays(monday, 6)

  useEffect(() => {
    if (!token) return
    let cancelled = false

    // This week and next, so "next class" still works late in the week.
    Promise.all([
      fetchStudentProfile(token),
      fetchStudentClasses(token, monday, addDays(monday, 13)),
      fetchUnreadCount(token).catch(() => null),
    ])
      .then(([profile, classes, unread]) => {
        if (!cancelled) setState({ status: 'ready', profile, classes, unread })
      })
      .catch((error: Error) => {
        if (!cancelled) setState({ status: 'error', message: error.message })
      })

    return () => {
      cancelled = true
    }
  }, [token, monday])

  const subtitle =
    state.status === 'ready' && state.profile.batchName
      ? `${state.profile.batchName} · ${state.profile.programmeName}`
      : 'Your classes and notices'

  return (
    <>
      <PageHeader title="Student Dashboard" subtitle={subtitle} />

      <div className="page-body student-page">
        {state.status === 'loading' && <p role="status">Loading your timetable…</p>}

        {state.status === 'error' && (
          <p role="alert" className="student-error">
            {state.message}
          </p>
        )}

        {state.status === 'ready' && (
          <DashboardContent {...state} today={today} sunday={sunday} />
        )}
      </div>
    </>
  )
}

function DashboardContent({
  profile,
  classes,
  unread,
  today,
  sunday,
}: {
  profile: StudentProfile
  classes: StudentClass[]
  unread: number | null
  today: string
  sunday: string
}) {
  if (!profile.batchId) {
    return (
      <section className="student-card student-notice" aria-label="Batch not set">
        <h2 className="student-card-title">Your account is not linked to a batch yet</h2>
        <p>
          Your timetable appears here once the faculty office places you in a batch.
          Please contact the administrator.
        </p>
      </section>
    )
  }

  const now = sriLankaTimeNow()
  const todays = classes.filter((c) => c.date === today)
  const thisWeek = classes.filter((c) => c.date <= sunday && isRunning(c))
  const next = classes.find(
    (c) =>
      isRunning(c) &&
      (c.date > today || (c.date === today && c.startTime > now)),
  )

  const stats = [
    { label: 'Classes today', value: String(todays.filter(isRunning).length) },
    { label: 'Classes this week', value: String(thisWeek.length) },
    {
      label: next
        ? `Next class · ${next.date === today ? 'Today' : shortDate(next.date)}, ${hhmm(next.startTime)}`
        : 'Next class',
      value: next ? next.subjectCode : '—',
    },
    { label: 'Unread notices', value: unread === null ? '—' : String(unread) },
  ]

  return (
    <>
      <section aria-label="Summary" className="student-stats">
        {stats.map((stat) => (
          <article key={stat.label} className="student-card student-stat">
            <p className="student-stat-value">{stat.value}</p>
            <p className="student-stat-label">{stat.label}</p>
          </article>
        ))}
      </section>

      <section className="student-card student-section" aria-labelledby="student-today-title">
        <div className="student-section-head">
          <h2 id="student-today-title" className="student-card-title">
            Today's classes
          </h2>
          <Link to="/student/timetable" className="student-link">
            View full timetable
          </Link>
        </div>

        {todays.length === 0 ? (
          <p className="student-empty">No classes today.</p>
        ) : (
          <ClassTable classes={todays} label="Today's classes" />
        )}
      </section>

      <section className="student-card student-section" aria-labelledby="student-batch-title">
        <h2 id="student-batch-title" className="student-card-title">
          My batch
        </h2>
        <dl className="student-details">
          <div>
            <dt>Name</dt>
            <dd>{profile.fullName}</dd>
          </div>
          <div>
            <dt>Batch</dt>
            <dd>{profile.batchName}</dd>
          </div>
          <div>
            <dt>Degree programme</dt>
            <dd>{profile.programmeName}</dd>
          </div>
          <div>
            <dt>Intake year</dt>
            <dd>{profile.intakeYear}</dd>
          </div>
        </dl>
      </section>
    </>
  )
}
