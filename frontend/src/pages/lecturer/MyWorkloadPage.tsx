import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { listAllocations } from '../../services/allocationService'
import type { Allocation } from '../../services/allocationService'
import { fetchProfile } from '../../services/meService'
import { listSemesters, listSessions } from '../../services/timetableService'
import type { Semester, Session } from '../../services/timetableService'
import { hours } from '../reports/useSemesters'
import NotLinkedNotice from './NotLinkedNotice'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

type State =
  | { status: 'loading' }
  | { status: 'not-linked' }
  | { status: 'no-semester' }
  | { status: 'error'; message: string }
  | { status: 'ready'; semester: Semester; allocations: Allocation[]; sessions: Session[] }

/**
 * Screen 30: the lecturer's teaching allocations and weekly hours. Lecturers cannot call the
 * coordinators' workload report, so this is built from their own allocations and sessions.
 */
export default function MyWorkloadPage() {
  const { token } = useAuth()
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let cancelled = false

    async function load(t: string): Promise<State> {
      const [profile, semesters] = await Promise.all([fetchProfile(t), listSemesters(t)])
      if (!profile.lecturerId) return { status: 'not-linked' }
      // ACTIVE first, then the newest.
      const semester = semesters[0]
      if (!semester) return { status: 'no-semester' }
      const [allocations, sessions] = await Promise.all([
        listAllocations(t, { lecturerId: profile.lecturerId, semesterId: semester.id }),
        listSessions(t, semester.id, { lecturerId: profile.lecturerId }),
      ])
      return { status: 'ready', semester, allocations, sessions }
    }

    load(token)
      .then((next) => {
        if (!cancelled) setState(next)
      })
      .catch((e: Error) => {
        if (!cancelled) setState({ status: 'error', message: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token])

  return (
    <>
      <PageHeader title="Lecturer Workload" subtitle="Review teaching allocations and weekly hours" />

      <div className="page-body coord-page">
        {state.status === 'loading' && <p role="status">Loading your workload…</p>}
        {state.status === 'not-linked' && <NotLinkedNotice />}
        {state.status === 'no-semester' && <p className="coord-muted">There are no semesters yet.</p>}
        {state.status === 'error' && (
          <p role="alert" className="coord-error">
            {state.message}
          </p>
        )}
        {state.status === 'ready' && <Workload {...state} />}

        <section className="coord-card" aria-labelledby="planning-title">
          <h2 id="planning-title" className="coord-card-title">
            Workload planning
          </h2>
          <p className="coord-muted">
            Your current load is visible to the coordinator during allocation. Any teaching-load
            limit requires faculty confirmation.
          </p>
        </section>
      </div>
    </>
  )
}

function Workload({
  semester,
  allocations,
  sessions,
}: {
  semester: Semester
  allocations: Allocation[]
  sessions: Session[]
}) {
  const weekly = allocations.reduce((sum, a) => sum + a.weeklyHours, 0)
  const batches = new Set(allocations.map((a) => a.batchName)).size
  const sessionCount = (offeringId: string) => sessions.filter((s) => s.offeringId === offeringId).length
  const rows = [...allocations].sort((a, b) => a.subjectCode.localeCompare(b.subjectCode))

  return (
    <>
      <section aria-label="Summary" className="coord-stats coord-stats-3">
        <div className="coord-card">
          <p className="coord-stat-value">{hours(weekly)}</p>
          <p className="coord-stat-label">Weekly teaching</p>
        </div>
        <div className="coord-card">
          <p className="coord-stat-value">{allocations.length}</p>
          <p className="coord-stat-label">Assigned subjects</p>
        </div>
        <div className="coord-card">
          <p className="coord-stat-value">{batches}</p>
          <p className="coord-stat-label">{batches === 1 ? 'Student batch' : 'Student batches'}</p>
        </div>
      </section>

      <section className="coord-card" aria-labelledby="allocations-title">
        <div className="coord-card-head">
          <h2 id="allocations-title" className="coord-card-title">
            My subject allocations
          </h2>
          <p className="coord-muted">
            Academic year {semester.academicYear} · Semester {semester.number}
          </p>
        </div>

        {rows.length === 0 ? (
          <p className="coord-muted">You have no teaching allocations in this semester yet.</p>
        ) : (
          <div className="coord-table-wrapper">
            <table className="coord-table coord-table-figma" aria-label="My subject allocations">
              <thead>
                <tr>
                  <th scope="col">Subject</th>
                  <th scope="col">Batch</th>
                  <th scope="col">Weekly hours</th>
                  <th scope="col">Sessions</th>
                  <th scope="col">Status</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((a) => {
                  const count = sessionCount(a.offeringId)
                  return (
                    <tr key={a.id}>
                      <td>
                        {a.subjectCode} · {a.subjectName}
                        {a.role === 'ASSISTANT' && <span className="coord-muted"> (assistant)</span>}
                      </td>
                      <td>{a.batchName}</td>
                      <td>
                        {a.weeklyHours} {a.weeklyHours === 1 ? 'hour' : 'hours'}
                      </td>
                      <td>
                        {count} {count === 1 ? 'session' : 'sessions'}
                      </td>
                      <td>
                        {count > 0 ? (
                          <span className="coord-badge coord-badge-ok">Assigned</span>
                        ) : (
                          <span className="coord-badge coord-badge-warning">Not timetabled yet</span>
                        )}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  )
}
