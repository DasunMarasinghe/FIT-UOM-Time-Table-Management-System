import { useEffect, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  deleteSession,
  lecturerName,
  listHalls,
  listLecturers,
  listOfferings,
  listSemesters,
  listSessions,
  weekdays,
} from '../../services/timetableService'
import type {
  Hall,
  Lecturer,
  Offering,
  Semester,
  Session,
  SessionRequest,
} from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import CancelClassDialog from './CancelClassDialog'
import MoveClassDialog from './MoveClassDialog'
import SemesterPicker from './SemesterPicker'
import SessionDetailsDialog from './SessionDetailsDialog'
import type { SessionAction } from './SessionDetailsDialog'
import SessionForm from './SessionForm'
import { dayLabels, minutesBetween, recurrenceLabels, sessionLabel, toInputTime, typeLabels } from './coordinatorText'
import './CoordinatorPages.css'

/** Data loaded for one key (semester, or semester + batch), so stale results are ignored. */
interface Loaded<T> {
  key: string
  items: T[]
}

/** The form edits sessions of one batch: the subject list comes from that batch. */
type FormState = { initial: Partial<SessionRequest>; sessionId?: string; batchId: string } | null

/** A dialog opened from "Session details" for one session. */
type ClassAction = { kind: 'reschedule' | 'relocate' | 'cancel'; session: Session } | null

type DeleteState = { session: Session; deleted: boolean; error: string | null; busy: boolean } | null

/** The builder shows one batch's, one lecturer's or one hall's week. */
type View = 'batch' | 'lecturer' | 'hall'

const viewLabels: Record<View, string> = { batch: 'Batch', lecturer: 'Lecturer', hall: 'Hall' }
const shortDays = { MONDAY: 'Mon', TUESDAY: 'Tue', WEDNESDAY: 'Wed', THURSDAY: 'Thu', FRIDAY: 'Fri' } as const

/** Figma 03 "Semester Timetable Builder": the week as a grid, one row per start time. */
export default function PlannerPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [halls, setHalls] = useState<Hall[]>([])
  const [lecturers, setLecturers] = useState<Lecturer[]>([])
  const [offerings, setOfferings] = useState<Loaded<Offering> | null>(null)
  const [sessions, setSessions] = useState<Loaded<Session> | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [form, setForm] = useState<FormState>(null)
  const [details, setDetails] = useState<Session | null>(null)
  const [classAction, setClassAction] = useState<ClassAction>(null)
  const [deleting, setDeleting] = useState<DeleteState>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [reload, setReload] = useState(0)

  // An empty value in the address (after a semester change) means "the first one".
  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''
  const semesterOfferings = useMemo(
    () => (offerings?.key === semesterId ? offerings.items : []),
    [offerings, semesterId],
  )

  const batches = useMemo(() => {
    const seen = new Map<string, string>()
    for (const o of semesterOfferings) seen.set(o.batchId, o.batchName)
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name))
  }, [semesterOfferings])

  const viewParam = params.get('view')
  const view: View = viewParam === 'lecturer' || viewParam === 'hall' ? viewParam : 'batch'
  const batchId = params.get('batchId') || batches[0]?.id || ''
  const lecturerId = params.get('lecturerId') || lecturers[0]?.id || ''
  const hallId = params.get('hallId') || halls[0]?.id || ''
  const shownId = view === 'batch' ? batchId : view === 'lecturer' ? lecturerId : hallId
  const sessionsKey = `${semesterId}|${view}|${shownId}|${reload}`

  useEffect(() => {
    if (!token) return
    let cancelled = false
    Promise.all([listSemesters(token), listHalls(token), listLecturers(token)])
      .then(([foundSemesters, foundHalls, foundLecturers]) => {
        if (cancelled) return
        setSemesters(foundSemesters)
        setHalls([...foundHalls].sort((a, b) => a.name.localeCompare(b.name)))
        setLecturers([...foundLecturers].sort((a, b) => a.fullName.localeCompare(b.fullName)))
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token])

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false
    listOfferings(token, semesterId)
      .then((items) => {
        if (!cancelled) setOfferings({ key: semesterId, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId])

  useEffect(() => {
    if (!token || !semesterId || !shownId) return
    let cancelled = false
    const filter =
      view === 'batch' ? { batchId: shownId } : view === 'lecturer' ? { lecturerId: shownId } : { hallId: shownId }
    listSessions(token, semesterId, filter)
      .then((items) => {
        if (!cancelled) setSessions({ key: sessionsKey, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId, view, shownId, sessionsKey])

  // "Schedule" on Unallocated Sessions opens the form for one subject.
  const preselected = params.get('offeringId')
  const openForm: FormState =
    form ?? (preselected && view === 'batch' ? { initial: { offeringId: preselected }, batchId } : null)

  function choose(changes: Record<string, string>) {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) next.set(key, value)
    next.delete('offeringId')
    setParams(next)
    setForm(null)
    setMessage(null)
  }

  function closeForm() {
    setForm(null)
    if (preselected) {
      const next = new URLSearchParams(params)
      next.delete('offeringId')
      setParams(next)
    }
  }

  function startAction(session: Session, action: SessionAction) {
    setDetails(null)
    setMessage(null)
    if (action === 'edit') setForm({ initial: session, sessionId: session.id, batchId: session.batchId })
    else if (action === 'delete') setDeleting({ session, deleted: false, error: null, busy: false })
    else setClassAction({ kind: action, session })
  }

  function classChanged(text: string) {
    setClassAction(null)
    setMessage(text)
    setReload((n) => n + 1)
  }

  async function confirmDelete() {
    if (!token || !deleting) return
    setDeleting({ ...deleting, busy: true, error: null })
    try {
      await deleteSession(token, deleting.session.id)
      setDeleting({ ...deleting, deleted: true, busy: false })
      setReload((n) => n + 1)
    } catch (e) {
      setDeleting({ ...deleting, busy: false, error: (e as Error).message })
    }
  }

  const batchOfferings = semesterOfferings.filter((o) => o.batchId === batchId)
  const formOfferings = openForm ? semesterOfferings.filter((o) => o.batchId === openForm.batchId) : []
  const loadingSessions = !sessions || sessions.key !== sessionsKey
  const semester = semesters?.find((s) => s.id === semesterId)
  const canChange = semester !== undefined && semester.status !== 'CLOSED'
  const shownSessions = loadingSessions ? [] : sessions!.items

  // One row per start time in this week, earliest first.
  const startTimes = [...new Set(shownSessions.map((s) => toInputTime(s.startTime)))].sort()

  return (
    <>
      <PageHeader title="Semester Timetable Builder" subtitle="Manage scheduled lectures and hall allocations" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        {semesters === null && !error && <p role="status">Loading…</p>}

        {semesters !== null && (
          <div className="filter-row coord-filters">
            <SemesterPicker
              semesters={semesters}
              value={semesterId}
              onChange={(id) => choose({ semesterId: id, batchId: '' })}
            />
            <label className="coord-field">
              <span>View by</span>
              <select value={view} onChange={(e) => choose({ view: e.target.value })}>
                {(Object.keys(viewLabels) as View[]).map((v) => (
                  <option key={v} value={v}>
                    {viewLabels[v]}
                  </option>
                ))}
              </select>
            </label>
            {view === 'batch' && (
              <label className="coord-field">
                <span>Batch</span>
                <select value={batchId} onChange={(e) => choose({ batchId: e.target.value })}>
                  {batches.length === 0 && <option value="">No batches with subjects</option>}
                  {batches.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.name}
                    </option>
                  ))}
                </select>
              </label>
            )}
            {view === 'lecturer' && (
              <label className="coord-field">
                <span>Lecturer</span>
                <select value={lecturerId} onChange={(e) => choose({ lecturerId: e.target.value })}>
                  {lecturers.length === 0 && <option value="">No lecturers</option>}
                  {lecturers.map((l) => (
                    <option key={l.id} value={l.id}>
                      {lecturerName(l)} ({l.departmentCode})
                    </option>
                  ))}
                </select>
              </label>
            )}
            {view === 'hall' && (
              <label className="coord-field">
                <span>Hall</span>
                <select value={hallId} onChange={(e) => choose({ hallId: e.target.value })}>
                  {halls.length === 0 && <option value="">No halls</option>}
                  {halls.map((h) => (
                    <option key={h.id} value={h.id}>
                      {h.name} ({h.capacity} seats)
                    </option>
                  ))}
                </select>
              </label>
            )}
          </div>
        )}

        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {semesters !== null && (
          <section className="coord-schedule" aria-labelledby="schedule-title">
            <div className="coord-card-head">
              <h2 id="schedule-title" className="coord-schedule-title">
                Weekly Schedule
              </h2>
              {view === 'batch' && batchOfferings.length > 0 && canChange && (
                <button
                  type="button"
                  className="coord-button-primary coord-button-large"
                  onClick={() => {
                    setMessage(null)
                    setForm({ initial: {}, batchId })
                  }}
                >
                  <span aria-hidden="true">+</span> Add Session
                </button>
              )}
            </div>

            {shownId && loadingSessions && !error && <p role="status">Loading sessions…</p>}

            {shownId && !loadingSessions && view !== 'batch' && (
              <p className="coord-muted">{weekSummary(shownSessions)}</p>
            )}

            {shownId && !loadingSessions && shownSessions.length === 0 && (
              <p className="coord-muted">No sessions in this week yet.</p>
            )}

            {shownId && !loadingSessions && shownSessions.length > 0 && (
              <div className="coord-grid-wrapper">
                <table className="coord-grid" aria-label="Weekly schedule">
                  <thead>
                    <tr>
                      <th scope="col">Time</th>
                      {weekdays.map((day) => (
                        <th key={day} scope="col">
                          <abbr title={dayLabels[day]}>{shortDays[day]}</abbr>
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {startTimes.map((time) => (
                      <tr key={time}>
                        <th scope="row">{time}</th>
                        {weekdays.map((day) => {
                          const here = shownSessions
                            .filter((s) => s.dayOfWeek === day && toInputTime(s.startTime) === time)
                            .sort((a, b) => (a.groupNumber ?? 0) - (b.groupNumber ?? 0) || a.subjectCode.localeCompare(b.subjectCode))
                          return (
                            <td key={day}>
                              {here.length === 0 && <div className="coord-grid-empty" />}
                              {here.map((s) => (
                                <GridCell
                                  key={s.id}
                                  session={s}
                                  view={view}
                                  onOpen={() => {
                                    setMessage(null)
                                    setDetails(s)
                                  }}
                                />
                              ))}
                            </td>
                          )
                        })}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}

            <div className="coord-schedule-foot">
              <p className="coord-muted">Showing timetable for selected {viewLabels[view].toLowerCase()}</p>
              <Link className="coord-link" to={`/coordinator/unscheduled?semesterId=${semesterId}`}>
                View unallocated sessions
              </Link>
            </div>
          </section>
        )}
      </div>

      {details && (
        <SessionDetailsDialog
          session={details}
          canChange={canChange}
          onAction={(action) => startAction(details, action)}
          onClose={() => setDetails(null)}
        />
      )}

      {openForm && token && formOfferings.length > 0 && (
        <SessionForm
          key={`${openForm.sessionId ?? 'new'}-${openForm.initial.offeringId ?? ''}`}
          token={token}
          offerings={formOfferings}
          halls={halls}
          initial={openForm.initial}
          sessionId={openForm.sessionId}
          onSaved={() => setReload((n) => n + 1)}
          onClose={closeForm}
        />
      )}

      {classAction && token && semester && classAction.kind === 'cancel' && (
        <CancelClassDialog
          token={token}
          semester={semester}
          sessionId={classAction.session.id}
          onDone={classChanged}
          onClose={() => setClassAction(null)}
        />
      )}

      {classAction && token && semester && classAction.kind !== 'cancel' && (
        <MoveClassDialog
          token={token}
          semester={semester}
          session={classAction.session}
          halls={halls}
          mode={classAction.kind}
          onDone={classChanged}
          onClose={() => setClassAction(null)}
        />
      )}

      {deleting && !deleting.deleted && (
        <Dialog
          title="Delete timetable session?"
          description={`Delete ${sessionLabel(deleting.session)}. Its future classes are removed; past ones stay. This is different from cancelling one class.`}
          onClose={() => setDeleting(null)}
        >
          {deleting.error && (
            <p role="alert" className="coord-error">
              {deleting.error}
            </p>
          )}
          <div className="coord-dialog-buttons">
            <button
              type="button"
              className="coord-button-primary"
              disabled={deleting.busy}
              onClick={() => void confirmDelete()}
            >
              Delete session
            </button>
            <button type="button" className="coord-button" onClick={() => setDeleting(null)}>
              Keep session
            </button>
          </div>
        </Dialog>
      )}

      {deleting?.deleted && (
        <Dialog
          title="Session deleted"
          description={`${deleting.session.subjectCode} on ${dayLabels[deleting.session.dayOfWeek]}s has been removed from the timetable.`}
          onClose={() => setDeleting(null)}
        >
          <div className="coord-dialog-buttons">
            <button type="button" className="coord-button-primary" onClick={() => setDeleting(null)}>
              Close
            </button>
          </div>
        </Dialog>
      )}
    </>
  )
}

/** "5 sessions · 9 hours in a normal week": odd- and even-week sessions count as half. */
function weekSummary(sessions: Session[]) {
  const weekly = sessions.filter((s) => s.recurrence !== 'ONCE')
  const minutes = weekly.reduce(
    (sum, s) =>
      sum + minutesBetween(s.startTime, s.endTime) * (s.recurrence === 'WEEKLY' ? 1 : 0.5),
    0,
  )
  const hours = Math.round((minutes / 60) * 10) / 10
  const count = `${sessions.length} ${sessions.length === 1 ? 'session' : 'sessions'}`
  return `${count} · ${hours} ${hours === 1 ? 'hour' : 'hours'} in a normal week`
}

interface GridCellProps {
  session: Session
  view: View
  onOpen: () => void
}

/** One session in the grid: the subject first, as in Figma, then when, where and who. */
function GridCell({ session: s, view, onOpen }: GridCellProps) {
  // A CA exam is one block however many rooms it uses, e.g. "CA exam · 3 rooms".
  const exam = s.source === 'EXAM'
  const markers = exam
    ? ['CA exam', ...(s.roomCount > 1 ? [`${s.roomCount} rooms`] : [])]
    : [
        ...(s.sessionType !== 'LECTURE' ? [typeLabels[s.sessionType]] : []),
        ...(s.recurrence !== 'WEEKLY' ? [recurrenceLabels[s.recurrence]] : []),
        ...(s.isOnline ? ['Online'] : []),
      ]
  const time = `${toInputTime(s.startTime)}–${toInputTime(s.endTime)}`
  // The lines are separate boxes; the label reads them as one sentence.
  const label = [
    `${s.subjectCode}${s.groupNumber !== null ? ` G${s.groupNumber}` : ''}`,
    `${dayLabels[s.dayOfWeek]} ${time}`,
    ...(view !== 'hall' && !s.isOnline ? [s.hallName] : []),
    ...(view !== 'lecturer' ? [s.lecturerName] : []),
    ...(view !== 'batch' ? [s.batchName] : []),
    ...markers,
  ].join(', ')

  return (
    <button
      type="button"
      className={`coord-grid-cell${exam ? ' coord-grid-cell-exam' : ''}`}
      aria-haspopup="dialog"
      aria-label={label}
      onClick={onOpen}
    >
      <span className="coord-grid-code">
        {s.subjectCode}
        {s.groupNumber !== null && ` G${s.groupNumber}`}
      </span>
      <span>{time}</span>
      {view !== 'hall' && !s.isOnline && <span>{s.hallName}</span>}
      {view !== 'lecturer' && <span>{s.lecturerName}</span>}
      {view !== 'batch' && <span>{s.batchName}</span>}
      {markers.length > 0 && <span className="coord-grid-markers">{markers.join(' · ')}</span>}
    </button>
  )
}
