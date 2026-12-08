import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { getCoordinatorDashboard } from '../../services/timetableService'
import type { CoordinatorDashboard } from '../../services/timetableService'
import { shortDate } from '../student/studentDates'
import './CoordinatorPages.css'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string; noActiveSemester: boolean }
  | { status: 'ready'; data: CoordinatorDashboard }

export default function CoordinatorDashboardPage() {
  const { token } = useAuth()
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let cancelled = false

    getCoordinatorDashboard(token)
      .then((data) => {
        if (!cancelled) setState({ status: 'ready', data })
      })
      .catch((error: Error & { code?: string | null }) => {
        if (!cancelled) {
          setState({
            status: 'error',
            message: error.message,
            noActiveSemester: error.code === 'NO_ACTIVE_SEMESTER',
          })
        }
      })

    return () => {
      cancelled = true
    }
  }, [token])

  const subtitle =
    state.status === 'ready'
      ? `${state.data.academicYear} · Semester ${state.data.number}`
      : 'Plan the timetable and keep it free of clashes'

  return (
    <>
      <PageHeader title="Coordinator Dashboard" subtitle={subtitle} />

      <div className="page-body coord-page">
        {state.status === 'loading' && <p role="status">Loading…</p>}

        {state.status === 'error' && (
          <p role="alert" className="coord-error">
            {state.noActiveSemester
              ? 'No semester is active yet. You can still plan any semester in the timetable planner.'
              : state.message}
          </p>
        )}

        {state.status === 'ready' && <Summary data={state.data} />}

        <section aria-label="Timetable tasks" className="coord-links">
          <article className="coord-card">
            <h2 className="coord-card-title">
              <Link className="coord-link" to="/coordinator/timetable">
                Timetable planner
              </Link>
            </h2>
            <p className="coord-muted">Add, change or remove weekly sessions batch by batch.</p>
          </article>
          <article className="coord-card">
            <h2 className="coord-card-title">
              <Link className="coord-link" to="/coordinator/problems">
                Problems and fixes
              </Link>
            </h2>
            <p className="coord-muted">Clashes and warnings in the saved timetable, with ranked fixes.</p>
          </article>
          <article className="coord-card">
            <h2 className="coord-card-title">
              <Link className="coord-link" to="/coordinator/unscheduled">
                Unscheduled subjects
              </Link>
            </h2>
            <p className="coord-muted">Subjects that still need weekly hours in the timetable.</p>
          </article>
        </section>
      </div>
    </>
  )
}

function Summary({ data }: { data: CoordinatorDashboard }) {
  const cards = [
    { label: 'Classes today', value: data.classesToday },
    { label: `Classes in the week of ${shortDate(data.weekStart)}`, value: data.classesThisWeek },
    { label: 'Cancelled this week', value: data.cancelledThisWeek },
    { label: 'Moved this week', value: data.movedThisWeek },
    { label: 'Blocking problems', value: data.blockingProblems, alert: data.blockingProblems > 0 },
    { label: 'Warnings', value: data.warningProblems },
    {
      label: 'Subjects not scheduled',
      value: data.offeringsNotScheduled,
      alert: data.offeringsNotScheduled > 0,
    },
    { label: 'Subjects partly scheduled', value: data.offeringsPartlyScheduled },
  ]

  return (
    <section aria-label="Summary" className="coord-stats">
      {cards.map((card) => (
        <article
          key={card.label}
          className={`coord-card${card.alert ? ' coord-stat-alert' : ''}`}
        >
          <p className="coord-stat-value">{card.value}</p>
          <p className="coord-stat-label">{card.label}</p>
        </article>
      ))}
    </section>
  )
}
