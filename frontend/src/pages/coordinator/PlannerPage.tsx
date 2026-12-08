import { useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  deleteSession,
  listHalls,
  listOfferings,
  listSemesters,
  listSessions,
  weekdays,
} from '../../services/timetableService'
import type {
  ClashItem,
  Hall,
  Offering,
  Semester,
  Session,
  SessionRequest,
  SessionSaved,
} from '../../services/timetableService'
import { shortDate } from '../student/studentDates'
import SemesterPicker from './SemesterPicker'
import SessionForm from './SessionForm'
import { dayLabels, recurrenceLabels, toInputTime, typeLabels } from './coordinatorText'
import './CoordinatorPages.css'

/** Data loaded for one key (semester, or semester + batch), so stale results are ignored. */
interface Loaded<T> {
  key: string
  items: T[]
}

type FormState = { initial: Partial<SessionRequest>; sessionId?: string } | null

export default function PlannerPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [halls, setHalls] = useState<Hall[]>([])
  const [offerings, setOfferings] = useState<Loaded<Offering> | null>(null)
  const [sessions, setSessions] = useState<Loaded<Session> | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [form, setForm] = useState<FormState>(null)
  const [message, setMessage] = useState<{ text: string; warnings: ClashItem[] } | null>(null)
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

  const batchId = params.get('batchId') || batches[0]?.id || ''
  const sessionsKey = `${semesterId}|${batchId}|${reload}`

  useEffect(() => {
    if (!token) return
    let cancelled = false
    Promise.all([listSemesters(token), listHalls(token)])
      .then(([foundSemesters, foundHalls]) => {
        if (cancelled) return
        setSemesters(foundSemesters)
        setHalls([...foundHalls].sort((a, b) => a.name.localeCompare(b.name)))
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
    if (!token || !semesterId || !batchId) return
    let cancelled = false
    listSessions(token, semesterId, batchId)
      .then((items) => {
        if (!cancelled) setSessions({ key: sessionsKey, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId, batchId, sessionsKey])

  // "Schedule" on the Unscheduled page opens the form for one subject.
  const preselected = params.get('offeringId')
  const openForm: FormState = form ?? (preselected ? { initial: { offeringId: preselected } } : null)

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

  function handleSaved(saved: SessionSaved) {
    closeForm()
    setMessage({
      text: `Saved ${saved.session.subjectCode} on ${dayLabels[saved.session.dayOfWeek]}s: ${saved.session.classCount} classes.`,
      warnings: saved.warnings,
    })
    setReload((n) => n + 1)
  }

  async function handleDelete(session: Session) {
    if (!token) return
    const label = `${session.subjectCode} on ${dayLabels[session.dayOfWeek]} ${toInputTime(session.startTime)}`
    if (!window.confirm(`Delete ${label}? Its future classes are removed; past ones stay.`)) return
    try {
      await deleteSession(token, session.id)
      setMessage({ text: `Deleted ${label}.`, warnings: [] })
      setReload((n) => n + 1)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const batchOfferings = semesterOfferings.filter((o) => o.batchId === batchId)
  const loadingSessions = !sessions || sessions.key !== sessionsKey
  const semester = semesters?.find((s) => s.id === semesterId)

  return (
    <>
      <PageHeader title="Timetable Planner" subtitle="Weekly sessions for one batch at a time" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        {semesters === null && !error && <p role="status">Loading…</p>}

        {semesters !== null && (
          <div className="coord-toolbar">
            <div className="coord-filters">
              <SemesterPicker
                semesters={semesters}
                value={semesterId}
                onChange={(id) => choose({ semesterId: id, batchId: '' })}
              />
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
            </div>

            {!openForm && batchOfferings.length > 0 && semester?.status !== 'CLOSED' && (
              <button
                type="button"
                className="coord-button-primary"
                onClick={() => {
                  setMessage(null)
                  setForm({ initial: {} })
                }}
              >
                Add session
              </button>
            )}
          </div>
        )}

        {message && (
          <div role="status" className="coord-success">
            {message.text}
            {message.warnings.length > 0 && (
              <ul>
                {message.warnings.map((w, i) => (
                  <li key={i}>
                    Warning, {shortDate(w.date)}: {w.message}
                  </li>
                ))}
              </ul>
            )}
          </div>
        )}

        {openForm && token && batchOfferings.length > 0 && (
          <SessionForm
            key={`${openForm.sessionId ?? 'new'}-${openForm.initial.offeringId ?? ''}`}
            token={token}
            offerings={batchOfferings}
            halls={halls}
            initial={openForm.initial}
            sessionId={openForm.sessionId}
            onSaved={handleSaved}
            onCancel={closeForm}
          />
        )}

        {batchId && loadingSessions && !error && <p role="status">Loading sessions…</p>}

        {batchId && !loadingSessions && (
          <section className="coord-week" aria-label="Weekly sessions">
            {weekdays.map((day) => {
              const daySessions = sessions!.items
                .filter((s) => s.dayOfWeek === day)
                .sort((a, b) => a.startTime.localeCompare(b.startTime))

              return (
                <section key={day} className="coord-day" aria-label={dayLabels[day]}>
                  <h2 className="coord-day-title">{dayLabels[day]}</h2>
                  {daySessions.length === 0 && <p className="coord-muted">No sessions</p>}
                  {daySessions.map((s) => (
                    <SessionCard
                      key={s.id}
                      session={s}
                      canEdit={semester?.status !== 'CLOSED'}
                      onEdit={() => {
                        setMessage(null)
                        setForm({ initial: s, sessionId: s.id })
                      }}
                      onDelete={() => void handleDelete(s)}
                    />
                  ))}
                </section>
              )
            })}
          </section>
        )}
      </div>
    </>
  )
}

interface SessionCardProps {
  session: Session
  canEdit: boolean
  onEdit: () => void
  onDelete: () => void
}

function SessionCard({ session: s, canEdit, onEdit, onDelete }: SessionCardProps) {
  const typeClass = s.sessionType === 'LAB' ? ' coord-session-lab' : s.sessionType === 'TUTORIAL' ? ' coord-session-tutorial' : ''

  return (
    <article className={`coord-session${typeClass}`} aria-label={`${s.subjectCode} ${typeLabels[s.sessionType]}`}>
      <p className="coord-session-title">
        {toInputTime(s.startTime)}–{toInputTime(s.endTime)} · {s.subjectCode}
      </p>
      <p>
        {typeLabels[s.sessionType]}
        {s.groupNumber !== null && ` · G${s.groupNumber}`} · {s.hallName}
      </p>
      <p>{s.lecturerName}</p>
      <div className="coord-badges">
        {s.isOnline && <span className="coord-badge">Online</span>}
        {s.recurrence !== 'WEEKLY' && (
          <span className="coord-badge">
            {recurrenceLabels[s.recurrence]}
            {s.onceDate && ` · ${shortDate(s.onceDate)}`}
          </span>
        )}
        <span className="coord-badge">{s.classCount} classes</span>
      </div>
      {canEdit && (
        <div className="coord-actions">
          <button type="button" className="coord-button" onClick={onEdit}>
            Edit
          </button>
          <button type="button" className="coord-button-danger" onClick={onDelete}>
            Delete
          </button>
        </div>
      )}
    </article>
  )
}
