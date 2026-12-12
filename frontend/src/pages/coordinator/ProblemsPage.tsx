import { Fragment, useEffect, useState } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  getFixes,
  listProblems,
  listSemesters,
  rescheduleClass,
  updateSession,
} from '../../services/timetableService'
import type {
  ClashFix,
  ClashFixes,
  Semester,
  TimetableProblem,
} from '../../services/timetableService'
import { shortDate } from '../student/studentDates'
import SemesterPicker from './SemesterPicker'
import { codeLabel, dayLabels, fixKindLabels, toInputTime } from './coordinatorText'
import './CoordinatorPages.css'

type FixesState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; data: ClashFixes }

/** Problems a better hall solves; the others need another time. */
const hallCodes = new Set(['HALL_CLASH', 'HALL_TOO_SMALL', 'HALL_CLOSED', 'MAINTENANCE', 'MISSING_EQUIPMENT'])

const actionLabel = (p: TimetableProblem) => (hallCodes.has(p.code) ? 'Find suitable hall' : 'Choose another slot')

/** Figma 31 "Clash Resolution": why each saved session is blocked, and the fixes that work. */
export default function ProblemsPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [problems, setProblems] = useState<{ key: string; items: TimetableProblem[] } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [openId, setOpenId] = useState<string | null>(null)
  const [fixes, setFixes] = useState<FixesState>({ status: 'loading' })
  const [reason, setReason] = useState('')
  const [reload, setReload] = useState(0)

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''
  const key = `${semesterId}|${reload}`

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listSemesters(token)
      .then((found) => {
        if (!cancelled) setSemesters(found)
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
    listProblems(token, semesterId)
      .then((items) => {
        if (!cancelled) setProblems({ key, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId, key])

  function showFixes(problem: TimetableProblem) {
    if (!token) return
    if (openId === problem.id) {
      setOpenId(null)
      return
    }
    setOpenId(problem.id)
    setFixes({ status: 'loading' })
    setReason(`Timetable change: ${codeLabel(problem.code).toLowerCase()}`)
    getFixes(token, problem.id)
      .then((data) => setFixes({ status: 'ready', data }))
      .catch((e: Error) => setFixes({ status: 'error', message: e.message }))
  }

  async function apply(problem: TimetableProblem, fix: ClashFix) {
    if (!token) return
    setError(null)
    try {
      if (fix.sessionUpdate) {
        await updateSession(token, problem.sessionId, fix.sessionUpdate)
      } else if (fix.occurrenceId && fix.date) {
        await rescheduleClass(token, fix.occurrenceId, {
          date: fix.date,
          startTime: fix.startTime,
          endTime: fix.endTime,
          hallId: fix.hallId,
          reason,
        })
      }
      setMessage(`Applied: ${fix.description}.`)
      setOpenId(null)
      setReload((n) => n + 1)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const loading = !problems || problems.key !== key
  const items = problems?.items ?? []
  const blockedSessions = new Set(items.filter((p) => p.severity === 'BLOCKING').map((p) => p.sessionId)).size
  const warnings = items.filter((p) => p.severity === 'WARNING').length
  const classesAffected = items.reduce((sum, p) => sum + p.dates.length, 0)

  return (
    <>
      <PageHeader title="Clash Resolution" subtitle="Find the exact blocking reason and apply a safe fix" />

      <div className="page-body coord-page">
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

        {semesterId && loading && !error && <p role="status">Loading problems…</p>}

        {!loading && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            <div className={`coord-card${blockedSessions > 0 ? ' coord-stat-alert' : ''}`}>
              <p className="coord-stat-value">{blockedSessions}</p>
              <p className="coord-stat-label">Blocked sessions</p>
            </div>
            <div className="coord-card">
              <p className={`coord-stat-value${warnings > 0 ? ' coord-stat-value-warning' : ''}`}>{warnings}</p>
              <p className="coord-stat-label">Warnings</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{classesAffected}</p>
              <p className="coord-stat-label">Classes affected</p>
            </div>
          </section>
        )}

        <section className="coord-card" aria-labelledby="problems-title">
          <div className="coord-card-head">
            <h2 id="problems-title" className="coord-card-title">
              Sessions needing correction
            </h2>
            {semesters !== null && (
              <SemesterPicker
                semesters={semesters}
                value={semesterId}
                onChange={(id) => {
                  setParams({ semesterId: id })
                  setOpenId(null)
                  setMessage(null)
                }}
              />
            )}
          </div>

          {!loading && items.length === 0 && (
            <p className="coord-muted">No problems in this semester&apos;s timetable.</p>
          )}

          {!loading && items.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="Timetable problems">
                <thead>
                  <tr>
                    <th scope="col">Session</th>
                    <th scope="col">Blocking reason</th>
                    <th scope="col">Conflict details</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((p) => (
                    <Fragment key={p.id}>
                      <tr>
                        <td>
                          {p.subjectCode} · {p.batchName}
                          {p.groupNumber !== null && ` · G${p.groupNumber}`}
                          <br />
                          <span className="coord-muted">
                            {p.lecturerName} · {p.hallName}
                          </span>
                        </td>
                        <td>
                          <span
                            className={`coord-badge coord-badge-${p.severity === 'BLOCKING' ? 'blocking' : 'warning'}`}
                          >
                            {p.severity === 'BLOCKING' ? 'Blocking' : 'Warning'}
                          </span>{' '}
                          {codeLabel(p.code)}
                        </td>
                        <td>
                          {p.message}
                          <br />
                          <span className="coord-muted">
                            {dayLabels[p.dayOfWeek]} {toInputTime(p.startTime)}–{toInputTime(p.endTime)} ·{' '}
                            {p.dates.length === 0
                              ? 'No classes'
                              : p.affectsEveryDate
                                ? `Every class (${p.dates.length})`
                                : p.dates.map(shortDate).join(', ')}
                          </span>
                        </td>
                        <td>
                          <button
                            type="button"
                            className="coord-link-button"
                            aria-expanded={openId === p.id}
                            aria-label={`${openId === p.id ? 'Hide fixes' : actionLabel(p)}: ${p.subjectCode} ${codeLabel(p.code)}`}
                            onClick={() => showFixes(p)}
                          >
                            {openId === p.id ? 'Hide fixes' : actionLabel(p)}
                          </button>
                        </td>
                      </tr>
                      {openId === p.id && (
                        <tr>
                          <td colSpan={4}>
                            <FixList
                              problem={p}
                              state={fixes}
                              reason={reason}
                              onReason={setReason}
                              onApply={(fix) => void apply(p, fix)}
                            />
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          <p className="coord-muted coord-checks-line">
            Validation: batch · lecturer · allocation · availability · hall occupancy · capacity
          </p>
        </section>

        <section className="coord-card" aria-labelledby="blocked-title">
          <h2 id="blocked-title" className="coord-card-title">
            Save blocked until resolved
          </h2>
          <p className="coord-muted">
            Each new or edited session, and its whole recurring series, is checked before saving. Two
            bookings cannot reserve the same hall, lecturer or batch at once.
          </p>
        </section>
      </div>
    </>
  )
}

interface FixListProps {
  problem: TimetableProblem
  state: FixesState
  reason: string
  onReason: (reason: string) => void
  onApply: (fix: ClashFix) => void
}

function FixList({ problem, state, reason, onReason, onApply }: FixListProps) {
  if (state.status === 'loading') return <p role="status">Finding fixes…</p>
  if (state.status === 'error') return <p className="coord-error">{state.message}</p>

  const { fixes, note } = state.data
  const oneClass = fixes.some((f) => f.kind === 'ONE_CLASS')

  return (
    <div className="coord-fixes" aria-label={`Fixes for ${problem.subjectCode}`}>
      {fixes.length === 0 && <p className="coord-muted">{note ?? 'No fix was found.'}</p>}
      {oneClass && (
        <label className="coord-field">
          <span>Reason (students will see it)</span>
          <input value={reason} onChange={(e) => onReason(e.target.value)} />
        </label>
      )}
      {fixes.map((fix) => (
        <div key={fix.rank} className="coord-fix">
          <span>
            <strong>
              {fix.rank}. {fixKindLabels[fix.kind]}:
            </strong>{' '}
            {fix.description}
            {fix.reasons.length > 0 && (
              <span className="coord-muted"> · {fix.reasons.join(', ')}</span>
            )}
          </span>
          <button
            type="button"
            className="coord-button-primary"
            disabled={fix.kind === 'ONE_CLASS' && reason.trim() === ''}
            onClick={() => onApply(fix)}
          >
            {fix.kind === 'ONE_CLASS' ? 'Move this class' : 'Apply to the session'}
          </button>
        </div>
      ))}
    </div>
  )
}
