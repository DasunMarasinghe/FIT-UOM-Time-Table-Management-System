import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'
import { listExams } from '../../services/examsService'
import type { ExamSummary } from '../../services/examsService'
import { fetchProfile } from '../../services/meService'
import { useSemesters } from '../reports/useSemesters'
import { hhmm, sriLankaTimeNow, sriLankaToday } from '../student/studentDates'
import ScheduleExamDialog from './ScheduleExamDialog'
import { examDate, examState, lengthLabel, roomCount, stateBadges, stateLabels, venueLabels } from './examText'
import type { ExamState } from './examText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './ExamPages.css'

interface Loaded {
  key: string
  exams: ExamSummary[]
}

/**
 * Figma 40: CA Exams. Lecturers schedule exams for their own subjects and coordinators for any;
 * administrators can look. Each exam links to its seating (Figma 41).
 */
export default function CaExamsPage() {
  const { token, user } = useAuth()
  const isCoordinator = hasRole(user, Roles.Coordinator)
  const isLecturer = hasRole(user, Roles.Lecturer)
  const canSchedule = isCoordinator || isLecturer
  const { semesters, error: semesterError } = useSemesters(token)
  const [semesterId, setSemesterId] = useState('')
  const [reload, setReload] = useState(0)
  const [data, setData] = useState<Loaded | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [subject, setSubject] = useState('')
  const [state, setState] = useState<ExamState | ''>('')
  const [scheduling, setScheduling] = useState(false)
  /** The signed-in lecturer's record id ('' when not linked); undefined until the profile is loaded. */
  const [profileLecturerId, setProfileLecturerId] = useState<string | undefined>(undefined)
  const schedulesAsLecturer = isLecturer && !isCoordinator
  // A coordinator schedules for any subject (null); a lecturer only for their own.
  const lecturerId = schedulesAsLecturer ? profileLecturerId : null

  // The open semester (ACTIVE first) until another one is chosen.
  const semester = semesters?.find((s) => s.id === semesterId) ?? semesters?.find((s) => s.status !== 'CLOSED') ?? semesters?.[0]
  const key = `${semester?.id}:${reload}`

  useEffect(() => {
    if (!token || !semester) return
    let stopped = false
    listExams(token, { semesterId: semester.id })
      .then((exams) => {
        if (!stopped) setData({ key, exams })
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, semester, key])

  // A lecturer schedules as themselves: the dialog lists only their subjects.
  useEffect(() => {
    if (!token || !schedulesAsLecturer || profileLecturerId !== undefined) return
    let stopped = false
    fetchProfile(token)
      .then((profile) => {
        if (!stopped) setProfileLecturerId(profile.lecturerId ?? '')
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, schedulesAsLecturer, profileLecturerId])

  const ready = data?.key === key ? data : null
  const today = sriLankaToday()
  const now = sriLankaTimeNow()
  const exams = useMemo(
    () => (ready?.exams ?? []).map((e) => ({ ...e, state: examState(e, today, now) })),
    [ready, today, now],
  )
  const live = exams.filter((e) => e.state !== 'CANCELLED')
  const upcoming = exams.filter((e) => e.state === 'SCHEDULED')
  const subjects = [...new Set(exams.map((e) => e.subjectCode))].sort()
  const shown = exams.filter((e) => (!subject || e.subjectCode === subject) && (!state || e.state === state))
  const notLinked = schedulesAsLecturer && lecturerId === ''

  const shownPage = usePagedRows(shown, (row) => row.id)

  return (
    <>
      <PageHeader title="CA Exams" subtitle="Schedule continuous-assessment exams and seat students by index number" />

      <div className="page-body coord-page">
        {(error || semesterError) && (
          <p role="alert" className="coord-error">
            {error ?? semesterError}
          </p>
        )}
        {!ready && !error && !semesterError && <p role="status">Loading CA exams…</p>}

        {ready && (
          <section aria-label="Summary" className="coord-stats">
            <div className="coord-card">
              <p className="coord-stat-value">{live.length}</p>
              <p className="coord-stat-label">CA exams this semester</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{upcoming.length}</p>
              <p className="coord-stat-label">Upcoming</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{live.reduce((sum, e) => sum + e.seatedStudents, 0)}</p>
              <p className="coord-stat-label">Seats allocated</p>
            </div>
          </section>
        )}

        <section className="coord-card" aria-labelledby="exams-title">
          <div className="coord-card-head">
            <h2 id="exams-title" className="coord-card-title">
              {schedulesAsLecturer ? 'My CA exams' : 'CA exams'}
            </h2>
            {canSchedule && (
              <button
                type="button"
                className="coord-button-primary"
                disabled={!semester || lecturerId === undefined || notLinked}
                onClick={() => setScheduling(true)}
              >
                + Schedule CA exam
              </button>
            )}
          </div>
          {notLinked && (
            <p className="coord-muted">
              Your account is not linked to a lecturer record yet, so you cannot schedule exams.
            </p>
          )}

          <div className="filter-row coord-filters">
            <label className="coord-field">
              <span>Subject</span>
              <select value={subject} onChange={(e) => setSubject(e.target.value)}>
                <option value="">All subjects</option>
                {subjects.map((s) => (
                  <option key={s} value={s}>
                    {s}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>Status</span>
              <select value={state} onChange={(e) => setState(e.target.value as ExamState | '')}>
                <option value="">All statuses</option>
                {(Object.keys(stateLabels) as ExamState[]).map((s) => (
                  <option key={s} value={s}>
                    {stateLabels[s]}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>Semester</span>
              <select value={semester?.id ?? ''} onChange={(e) => setSemesterId(e.target.value)}>
                {semesters?.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.academicYear} · Semester {s.number}
                  </option>
                ))}
              </select>
            </label>
          </div>

          {ready && shown.length === 0 && (
            <p className="coord-muted">
              {exams.length === 0 ? 'No CA exams are scheduled in this semester yet.' : 'No CA exams match.'}
            </p>
          )}

          {ready && shown.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="CA exams">
                <thead>
                  <tr>
                    <th scope="col">Subject · Batch</th>
                    <th scope="col">Date and time</th>
                    <th scope="col">Length</th>
                    <th scope="col">Venue</th>
                    <th scope="col">Rooms</th>
                    <th scope="col">Status</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shownPage.rows.map((e) => (
                    <tr key={e.id}>
                      <td>
                        {e.subjectCode} · {e.batchName}
                      </td>
                      <td>
                        {examDate(e.date)}, {hhmm(e.startTime)}–{hhmm(e.endTime)}
                      </td>
                      <td>{lengthLabel(e.durationMinutes)}</td>
                      <td>{venueLabels[e.venueType]}</td>
                      <td>{roomCount(e.venueType, e.roomCount)}</td>
                      <td>
                        <span className={stateBadges[e.state]}>{stateLabels[e.state]}</span>
                      </td>
                      <td>
                        <Link
                          className="coord-link"
                          to={`/exams/${e.id}`}
                          aria-label={`View seating for ${e.subjectCode} on ${examDate(e.date)}`}
                        >
                          View seating
                        </Link>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <Pagination label="Exam pages" {...shownPage.pagination} />
            </div>
          )}
        </section>

        <section className="coord-card" aria-labelledby="seating-title">
          <h2 id="seating-title" className="coord-card-title">
            How seating works
          </h2>
          <p className="coord-muted">
            Only times when the batch and {isCoordinator ? 'the lecturer' : 'you'} are both free are offered. Students
            sit in index-number order, filling each room up to its capacity.
          </p>
        </section>
      </div>

      {scheduling && token && semester && lecturerId !== undefined && (
        <ScheduleExamDialog
          token={token}
          semester={semester}
          lecturerId={lecturerId}
          onBooked={() => setReload((n) => n + 1)}
          onClose={() => setScheduling(false)}
        />
      )}
    </>
  )
}
