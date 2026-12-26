import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import {
  approveClassRequest,
  cancelClassRequest,
  changeRequestTime,
  rejectClassRequest,
} from '../../services/requestsService'
import type { ClassRequest } from '../../services/requestsService'
import { listHalls } from '../../services/timetableService'
import type { Hall } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import { hhmm, shortDate } from '../student/studentDates'
import { isOpen, statusBadges, statusLabels, typeLabels } from './requestText'
import { REASON_MAX_LENGTH } from '../../constants/limits'

interface RequestDetailsDialogProps {
  token: string
  request: ClassRequest
  /** The person may approve or reject (coordinator or admin). */
  canDecide: boolean
  /** The person sent this request. */
  isRequester: boolean
  onChanged: (message: string) => void
  onClose: () => void
}

const withSeconds = (time: string) => (time.length === 5 ? `${time}:00` : time)

/** What a request is, who approved it so far, and the actions the person may take on it. */
export default function RequestDetailsDialog({
  token,
  request,
  canDecide,
  isRequester,
  onChanged,
  onClose,
}: RequestDetailsDialogProps) {
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [halls, setHalls] = useState<Hall[]>([])
  const [hallId, setHallId] = useState(request.hallId)
  const [date, setDate] = useState(request.date)
  const [startTime, setStartTime] = useState(hhmm(request.startTime))
  const [endTime, setEndTime] = useState(hhmm(request.endTime))

  const needsTime = isRequester && request.status === 'NEEDS_NEW_TIME'

  useEffect(() => {
    if (!needsTime) return
    let stopped = false
    listHalls(token)
      .then((found) => {
        if (!stopped) setHalls(found)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, needsTime])

  async function run(action: () => Promise<unknown>, done: string) {
    setBusy(true)
    setError(null)
    try {
      await action()
      onChanged(done)
    } catch (e) {
      setBusy(false)
      setError(e instanceof ApiError ? e.message : (e as Error).message)
    }
  }

  const label = `${request.subjectCode} · ${typeLabels[request.type]}`

  function approve() {
    void run(() => approveClassRequest(token, request.id, reason.trim() || undefined), `${label} was approved.`)
  }

  function reject() {
    if (!reason.trim()) {
      setReasonError('Give a reason so the requester knows what to change.')
      return
    }
    setReasonError(null)
    void run(() => rejectClassRequest(token, request.id, reason.trim()), `${label} was rejected.`)
  }

  function sendTime(event: FormEvent) {
    event.preventDefault()
    if (!date || !startTime || !endTime || !hallId) {
      setError('Choose a date, a start and end time, and a hall.')
      return
    }
    void run(
      () =>
        changeRequestTime(token, request.id, {
          hallId,
          date,
          startTime: withSeconds(startTime),
          endTime: withSeconds(endTime),
        }),
      `The new time for ${label} was sent for review.`,
    )
  }

  return (
    <Dialog
      title={`Request — ${label}`}
      description={`${request.subjectName} · ${request.batchName}`}
      onClose={onClose}
    >
      <div className="coord-dialog-body">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        <dl className="detail-list">
          <dt>Status</dt>
          <dd>
            <span className={statusBadges[request.status]}>{statusLabels[request.status]}</span>
          </dd>
          <dt>Requested class</dt>
          <dd>
            {shortDate(request.date)}, {hhmm(request.startTime)}–{hhmm(request.endTime)}
          </dd>
          <dt>Hall</dt>
          <dd>
            {request.hallName}
            {request.isOnline ? ' (online)' : ''}
          </dd>
          <dt>Lecturer</dt>
          <dd>{request.lecturerName}</dd>
          <dt>Purpose</dt>
          <dd>{request.purpose}</dd>
          {request.participants !== null && (
            <>
              <dt>Expected students</dt>
              <dd>{request.participants}</dd>
            </>
          )}
          <dt>Approvals</dt>
          <dd>
            {request.approvalsGiven} of {request.requiredApprovals}
          </dd>
          {request.decisionComment && (
            <>
              <dt>Comment</dt>
              <dd>{request.decisionComment}</dd>
            </>
          )}
        </dl>

        {request.approvals.length > 0 && (
          <ul className="coord-muted" aria-label="Decisions so far">
            {request.approvals.map((a) => (
              <li key={`${a.round}-${a.step}`}>
                {a.approverName}: {a.decision === 'APPROVED' ? 'approved' : 'rejected'}
                {a.comment ? ` — ${a.comment}` : ''}
              </li>
            ))}
          </ul>
        )}

        {isRequester && !canDecide && request.status === 'PENDING' && (
          <p className="coord-muted">This is your own request. A coordinator or an administrator will decide it.</p>
        )}

        {canDecide && request.status === 'PENDING' && (
          <>
            <label className="coord-field">
              <span>Comment or reason</span>
              <input value={reason} maxLength={REASON_MAX_LENGTH} onChange={(e) => setReason(e.target.value)} />
            </label>
            {reasonError && <p className="coord-field-error">{reasonError}</p>}
            <div className="coord-dialog-buttons">
              <button type="button" className="coord-button-primary" disabled={busy} onClick={approve}>
                Approve
              </button>
              <button type="button" className="coord-button" disabled={busy} onClick={reject}>
                Reject
              </button>
            </div>
          </>
        )}

        {needsTime && (
          <form onSubmit={sendTime} noValidate aria-label="Choose a new time">
            <p className="coord-muted">The coordinator asked for another time. Choose one and send it again.</p>
            <label className="coord-field">
              <span>New date</span>
              <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
            </label>
            <label className="coord-field">
              <span>New start time</span>
              <input type="time" value={startTime} onChange={(e) => setStartTime(e.target.value)} />
            </label>
            <label className="coord-field">
              <span>New end time</span>
              <input type="time" value={endTime} onChange={(e) => setEndTime(e.target.value)} />
            </label>
            <label className="coord-field">
              <span>New hall</span>
              <select value={hallId} onChange={(e) => setHallId(e.target.value)}>
                {halls.length === 0 && <option value={request.hallId}>{request.hallName}</option>}
                {halls.map((h) => (
                  <option key={h.id} value={h.id}>
                    {h.name} · {h.capacity} seats
                  </option>
                ))}
              </select>
            </label>
            <div className="coord-dialog-buttons">
              <button type="submit" className="coord-button-primary" disabled={busy}>
                Send new time
              </button>
            </div>
          </form>
        )}

        <div className="coord-dialog-buttons">
          {isRequester && isOpen(request.status) && (
            <button
              type="button"
              className="coord-button"
              disabled={busy}
              onClick={() => void run(() => cancelClassRequest(token, request.id), `${label} was withdrawn.`)}
            >
              Withdraw request
            </button>
          )}
          <button type="button" className="coord-button" onClick={onClose}>
            Close
          </button>
        </div>
      </div>
    </Dialog>
  )
}
