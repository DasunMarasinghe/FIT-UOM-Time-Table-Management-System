import { useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { listSessionChanges } from '../../services/allocationService'
import type { ChangeType, SessionChange } from '../../services/allocationService'
import { listOfferings } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import { useSemesters } from '../reports/useSemesters'
import { hhmm, shortDate } from '../student/studentDates'
import CancelClassDialog from './CancelClassDialog'
import SemesterPicker from './SemesterPicker'
import './CoordinatorPages.css'
import '../common/SharedPages.css'

const changeLabels: Record<ChangeType, string> = {
  CANCEL: 'Cancelled',
  RESCHEDULE: 'Rescheduled',
  RELOCATE: 'Relocated',
}

const changeBadges: Record<ChangeType, string> = {
  CANCEL: 'coord-badge coord-badge-blocking',
  RESCHEDULE: 'coord-badge coord-badge-info',
  RELOCATE: 'coord-badge',
}

interface Data {
  key: string
  changes: SessionChange[]
}

/** "26 Oct 2026" -> "26 Oct" for the table, as in Figma. */
const dayMonth = (date: string) => shortDate(date).replace(/ \d{4}$/, '')

const before = (c: SessionChange) =>
  `${shortDate(c.previousDate)}, ${hhmm(c.previousStartTime)}–${hhmm(c.previousEndTime)}, ${c.previousHallName}`

function after(c: SessionChange) {
  if (c.type === 'CANCEL') return 'Cancelled'
  const date = c.newDate ?? c.previousDate
  const start = c.newStartTime ?? c.previousStartTime
  const end = c.newEndTime ?? c.previousEndTime
  return `${shortDate(date)}, ${hhmm(start)}–${hhmm(end)}, ${c.newHallName ?? c.previousHallName}`
}

/** Screen 09: cancellations, reschedules and relocations this semester, with their reasons. */
export default function SessionChangesPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const { semesters, error: semestersError } = useSemesters(token)
  const [batches, setBatches] = useState<{ key: string; items: { id: string; name: string }[] } | null>(null)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [type, setType] = useState<ChangeType | ''>('')
  const [details, setDetails] = useState<SessionChange | null>(null)
  const [cancelling, setCancelling] = useState(false)
  const [message, setMessage] = useState<string | null>(null)

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''
  const semester = semesters?.find((s) => s.id === semesterId)
  const batchId = params.get('batchId') ?? ''
  const key = `${semesterId}|${batchId}|${reload}`

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false
    listOfferings(token, semesterId)
      .then((offerings) => {
        if (cancelled) return
        const seen = new Map(offerings.map((o) => [o.batchId, o.batchName]))
        const items = [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name))
        setBatches({ key: semesterId, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId])

  useEffect(() => {
    if (!token || !semester) return
    let cancelled = false
    listSessionChanges(token, {
      from: semester.startDate,
      to: semester.endDate,
      batchId: batchId || undefined,
    })
      .then((changes) => {
        if (!cancelled) setData({ key, changes })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semester, batchId, key])

  const ready = data?.key === key ? data : null
  const counts = useMemo(() => {
    const result: Record<ChangeType, number> = { CANCEL: 0, RESCHEDULE: 0, RELOCATE: 0 }
    for (const c of ready?.changes ?? []) result[c.type]++
    return result
  }, [ready])
  const shown = (ready?.changes ?? []).filter((c) => !type || c.type === type)
  const batchItems = batches?.key === semesterId ? batches.items : []

  function choose(changes: Record<string, string>) {
    const next = new URLSearchParams(params)
    for (const [name, value] of Object.entries(changes)) {
      if (value) next.set(name, value)
      else next.delete(name)
    }
    setParams(next)
    setMessage(null)
  }

  return (
    <>
      <PageHeader title="Session Changes" subtitle="Track cancellations, reschedules and relocations with reasons" />

      <div className="page-body coord-page">
        {(error || semestersError) && (
          <p role="alert" className="coord-error">
            {error ?? semestersError}
          </p>
        )}
        {semesters?.length === 0 && <p className="coord-muted">There are no semesters yet.</p>}
        {semester && !ready && !error && <p role="status">Loading session changes…</p>}

        {ready && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            {(Object.keys(changeLabels) as ChangeType[]).map((t) => (
              <div key={t} className="coord-card">
                <p className="coord-stat-value">{counts[t]}</p>
                <p className="coord-stat-label">{changeLabels[t]}</p>
              </div>
            ))}
          </section>
        )}

        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        <section className="coord-card" aria-labelledby="changes-title">
          <div className="coord-card-head">
            <h2 id="changes-title" className="coord-card-title">
              Recent session changes
            </h2>
            {semester && semester.status !== 'CLOSED' && (
              <button
                type="button"
                className="coord-button"
                onClick={() => {
                  setMessage(null)
                  setCancelling(true)
                }}
              >
                Cancel a class
              </button>
            )}
          </div>

          <div className="filter-row coord-filters">
            <label className="coord-field">
              <span>Change type</span>
              <select value={type} onChange={(e) => setType(e.target.value as ChangeType | '')}>
                <option value="">All change types</option>
                {(Object.keys(changeLabels) as ChangeType[]).map((t) => (
                  <option key={t} value={t}>
                    {changeLabels[t]}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>Batch</span>
              <select value={batchId} onChange={(e) => choose({ batchId: e.target.value })}>
                <option value="">All batches</option>
                {batchItems.map((b) => (
                  <option key={b.id} value={b.id}>
                    {b.name}
                  </option>
                ))}
              </select>
            </label>
            {semesters && semesters.length > 0 && (
              <SemesterPicker
                semesters={semesters}
                value={semesterId}
                onChange={(id) => choose({ semesterId: id, batchId: '' })}
              />
            )}
          </div>

          {ready && shown.length === 0 && (
            <p className="coord-muted">No classes were changed{type ? ' this way' : ''} in this semester yet.</p>
          )}

          {ready && shown.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="Session changes">
                <thead>
                  <tr>
                    <th scope="col">Session</th>
                    <th scope="col">Change</th>
                    <th scope="col">Reason</th>
                    <th scope="col">Affected users</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shown.map((c) => (
                    <tr key={c.id}>
                      <td>
                        {c.subjectCode} · {dayMonth(c.previousDate)}
                      </td>
                      <td>
                        <span className={changeBadges[c.type]}>{changeLabels[c.type]}</span>
                      </td>
                      <td>{c.reason}</td>
                      <td>{c.batchName} + lecturer</td>
                      <td>
                        <button
                          type="button"
                          className="coord-link-button"
                          aria-label={`View details of ${c.subjectCode} ${dayMonth(c.previousDate)}`}
                          onClick={() => setDetails(c)}
                        >
                          View details
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <section className="coord-card" aria-labelledby="notify-title">
          <h2 id="notify-title" className="coord-card-title">
            Notify affected users
          </h2>
          <p className="coord-muted">
            Every saved change records a reason and notifies the affected students and lecturers by
            email and in-app alert.
          </p>
        </section>
      </div>

      {details && (
        <Dialog
          title={`Details — ${details.subjectCode} · ${dayMonth(details.previousDate)}`}
          description={`${details.subjectCode} ${details.subjectName} · ${changeLabels[details.type]}`}
          onClose={() => setDetails(null)}
        >
          <div className="coord-dialog-body">
            <dl className="detail-list">
              <dt>Batch</dt>
              <dd>{details.batchName}</dd>
              <dt>Lecturer</dt>
              <dd>{details.lecturerName}</dd>
              <dt>Before</dt>
              <dd>{before(details)}</dd>
              <dt>After</dt>
              <dd>{after(details)}</dd>
              <dt>Reason</dt>
              <dd>{details.reason}</dd>
              <dt>Changed by</dt>
              <dd>
                {details.changedBy}, {shortDate(details.changedAt.slice(0, 10))}
              </dd>
            </dl>
            <div className="coord-dialog-buttons">
              <button type="button" className="coord-button" onClick={() => setDetails(null)}>
                Close
              </button>
            </div>
          </div>
        </Dialog>
      )}

      {cancelling && token && semester && (
        <CancelClassDialog
          token={token}
          semester={semester}
          onDone={(text) => {
            setCancelling(false)
            setMessage(text)
            setReload((n) => n + 1)
          }}
          onClose={() => setCancelling(false)}
        />
      )}
    </>
  )
}
