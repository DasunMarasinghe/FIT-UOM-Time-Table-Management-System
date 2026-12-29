import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'
import { cancelExam, getExam } from '../../services/examsService'
import type { Exam } from '../../services/examsService'
import { fetchProfile } from '../../services/meService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { useSemesters } from '../reports/useSemesters'
import { hhmm, sriLankaTimeNow, sriLankaToday } from '../student/studentDates'
import ScheduleExamDialog from './ScheduleExamDialog'
import { examDate, examState, lengthLabel, roomCount, stateBadges, stateLabels, venueLabels } from './examText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './ExamPages.css'
import { REASON_MAX_LENGTH } from '../../constants/limits'

/** Figma 41: one CA exam, its rooms and the index range seated in each. */
export default function ExamDetailsPage() {
  const { examId = '' } = useParams()
  const { token, user } = useAuth()
  const isCoordinator = hasRole(user, Roles.Coordinator)
  const isLecturer = hasRole(user, Roles.Lecturer)
  const canSchedule = isCoordinator || isLecturer
  const canList = canSchedule || hasRole(user, Roles.Admin)
  // Hall pages are open to administrators and hall managers only.
  const canOpenHalls = hasRole(user, Roles.Admin) || hasRole(user, Roles.HallManager)
  const { semesters } = useSemesters(canSchedule ? token : null)
  const [exam, setExam] = useState<Exam | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [moving, setMoving] = useState(false)
  const [cancelling, setCancelling] = useState(false)
  const [profileLecturerId, setProfileLecturerId] = useState<string | null | undefined>(undefined)
  // Moving lists the lecturer's own subjects only; a coordinator may move any exam.
  const lecturerId = isCoordinator ? null : profileLecturerId

  useEffect(() => {
    if (!token) return
    let stopped = false
    getExam(token, examId)
      .then((found) => {
        if (!stopped) setExam(found)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, examId])

  useEffect(() => {
    if (!token || !moving || isCoordinator || profileLecturerId !== undefined) return
    let stopped = false
    fetchProfile(token)
      .then((profile) => {
        if (!stopped) setProfileLecturerId(profile.lecturerId)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, moving, profileLecturerId, isCoordinator])

  const state = exam ? examState(exam, sriLankaToday(), sriLankaTimeNow()) : null
  const changeable = canSchedule && state === 'SCHEDULED'
  const semester = semesters?.find((s) => s.id === exam?.semesterId)

  return (
    <>
      <PageHeader
        title={exam ? `CA Exam · ${exam.subjectCode}` : 'CA Exam'}
        subtitle={exam ? `${exam.subjectName} · ${exam.batchName}` : undefined}
      />

      <div className="page-body coord-page">
        {canList && (
          <Link className="coord-link" to="/exams">
            ← CA Exams
          </Link>
        )}
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}
        {!exam && !error && <p role="status">Loading the exam…</p>}

        {exam && state && (
          <>
            <section className="coord-card" aria-labelledby="summary-title">
              <div className="coord-card-head">
                <h2 id="summary-title" className="coord-card-title">
                  Summary
                </h2>
                <span className={stateBadges[state]}>{stateLabels[state]}</span>
              </div>
              <dl className="exam-summary">
                <div>
                  <dt>Date</dt>
                  <dd>{examDate(exam.date)}</dd>
                </div>
                <div>
                  <dt>Time</dt>
                  <dd>
                    {hhmm(exam.startTime)}–{hhmm(exam.endTime)}
                  </dd>
                </div>
                <div>
                  <dt>Length</dt>
                  <dd>{lengthLabel(exam.durationMinutes)}</dd>
                </div>
                <div>
                  <dt>Venue type</dt>
                  <dd>{venueLabels[exam.venueType]}</dd>
                </div>
                <div>
                  <dt>Students</dt>
                  <dd>
                    {exam.seatedStudents} seated in {roomCount(exam.venueType, exam.rooms.length)}
                  </dd>
                </div>
              </dl>
              {exam.status === 'CANCELLED' && exam.cancelReason && (
                <p className="coord-muted">Cancelled: {exam.cancelReason}</p>
              )}
            </section>

            {exam.missingIndexNumbers > 0 && exam.status === 'SCHEDULED' && (
              <p className="coord-warning-box">
                {exam.missingIndexNumbers} {exam.missingIndexNumbers === 1 ? 'student has' : 'students have'} no index
                number and {exam.missingIndexNumbers === 1 ? 'is' : 'are'} not seated.
              </p>
            )}

            <section className="coord-card" aria-labelledby="seating-title">
              <h2 id="seating-title" className="coord-card-title">
                Seating
              </h2>
              <div className="coord-table-wrapper">
                <table className="coord-table" aria-label="Seating by room">
                  <thead>
                    <tr>
                      <th scope="col">Room</th>
                      <th scope="col">Building</th>
                      <th scope="col">Seats</th>
                      <th scope="col">Index range</th>
                      <th scope="col">Students</th>
                    </tr>
                  </thead>
                  <tbody>
                    {exam.rooms.map((r) => (
                      <tr key={r.hallId}>
                        <td>
                          {canOpenHalls ? (
                            <Link className="coord-link" to={`/halls/${r.hallId}`}>
                              {r.hallName}
                            </Link>
                          ) : (
                            r.hallName
                          )}
                        </td>
                        <td>{r.buildingName}</td>
                        <td>{r.usableSeats}</td>
                        <td>{r.firstIndex ? `${r.firstIndex}–${r.lastIndex}` : '—'}</td>
                        <td>{r.studentCount}</td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr className="exam-total">
                      <th scope="row" colSpan={5}>
                        {exam.totalSeats} seats · {exam.seatedStudents} students ·{' '}
                        {exam.totalSeats - exam.seatedStudents} spare
                      </th>
                    </tr>
                  </tfoot>
                </table>
              </div>
            </section>

            <div className="exam-actions">
              <button
                type="button"
                className="coord-button"
                disabled
                title="The seating list PDF is on its way."
              >
                Download seating list
              </button>
              {changeable && (
                <>
                  <button
                    type="button"
                    className="coord-button"
                    disabled={!semester}
                    onClick={() => {
                      setMessage(null)
                      setMoving(true)
                    }}
                  >
                    Move exam
                  </button>
                  <button
                    type="button"
                    className="exam-cancel-button"
                    onClick={() => {
                      setMessage(null)
                      setCancelling(true)
                    }}
                  >
                    Cancel exam
                  </button>
                </>
              )}
            </div>
          </>
        )}
      </div>

      {moving && token && exam && semester && lecturerId !== undefined && (
        <ScheduleExamDialog
          token={token}
          semester={semester}
          lecturerId={lecturerId}
          moving={exam}
          onBooked={(moved) => setExam(moved)}
          onClose={() => setMoving(false)}
        />
      )}
      {cancelling && token && exam && (
        <CancelExamDialog
          token={token}
          exam={exam}
          onCancelled={(cancelled) => {
            setExam(cancelled)
            setCancelling(false)
            setMessage('The exam is cancelled and its rooms are free again.')
          }}
          onClose={() => setCancelling(false)}
        />
      )}
    </>
  )
}

interface CancelExamDialogProps {
  token: string
  exam: Exam
  onCancelled: (exam: Exam) => void
  onClose: () => void
}

function CancelExamDialog({ token, exam, onCancelled, onClose }: CancelExamDialogProps) {
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | undefined>(undefined)
  const [busy, setBusy] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!reason.trim()) {
      setError('Give a reason. It is shown to the students.')
      return
    }
    setBusy(true)
    try {
      onCancelled(await cancelExam(token, exam.id, reason.trim()))
    } catch (e) {
      setBusy(false)
      setError((e as Error).message)
    }
  }

  return (
    <Dialog
      title="Cancel CA exam"
      description={`${exam.subjectCode} for ${exam.batchName} on ${examDate(exam.date)}, ${hhmm(exam.startTime)}. Its rooms are freed.`}
      onClose={onClose}
    >
      <form onSubmit={(e) => void submit(e)} noValidate aria-label="Cancel CA exam">
        <Field required label="Reason" error={error}>
          {(input) => (
            <input
              {...input}
              maxLength={REASON_MAX_LENGTH}
              placeholder="Moved to the end-semester exam"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          )}
        </Field>
        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-danger" disabled={busy}>
            Cancel exam
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Keep exam
          </button>
        </div>
      </form>
    </Dialog>
  )
}
