import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import {
  TimetableApiError,
  createSession,
  findFreeSlots,
  listAllocations,
  updateSession,
  validateSession,
  weekdays,
} from '../../services/timetableService'
import type {
  Allocation,
  ClashCheck,
  ClashItem,
  FreeSlot,
  Hall,
  Offering,
  Recurrence,
  SessionRequest,
  SessionSaved,
  SessionType,
  Weekday,
} from '../../services/timetableService'
import { shortDate } from '../student/studentDates'
import {
  dayLabels,
  minutesBetween,
  recurrenceLabels,
  toApiTime,
  toInputTime,
  typeLabels,
} from './coordinatorText'

interface SessionFormProps {
  token: string
  offerings: Offering[]
  halls: Hall[]
  /** Values to start from: a session being edited, or a preselected subject. */
  initial: Partial<SessionRequest>
  /** Set when editing a saved session. */
  sessionId?: string
  onSaved: (saved: SessionSaved) => void
  onCancel: () => void
}

interface Values {
  offeringId: string
  lecturerId: string
  hallId: string
  dayOfWeek: Weekday
  startTime: string
  endTime: string
  sessionType: SessionType
  recurrence: Recurrence
  onceDate: string
  isOnline: boolean
  groupNumber: string
}

type Feedback =
  | { kind: 'none' }
  | { kind: 'checked'; result: ClashCheck }
  | { kind: 'error'; message: string; clashes: ClashItem[]; warnings: ClashItem[] }

function startValues(initial: Partial<SessionRequest>, offerings: Offering[]): Values {
  return {
    offeringId: initial.offeringId ?? offerings[0]?.id ?? '',
    lecturerId: initial.lecturerId ?? '',
    hallId: initial.hallId ?? '',
    dayOfWeek: initial.dayOfWeek ?? 'MONDAY',
    startTime: toInputTime(initial.startTime ?? '08:15'),
    endTime: toInputTime(initial.endTime ?? '10:15'),
    sessionType: initial.sessionType ?? 'LECTURE',
    recurrence: initial.recurrence ?? 'WEEKLY',
    onceDate: initial.onceDate ?? '',
    isOnline: initial.isOnline ?? false,
    groupNumber: initial.groupNumber ? String(initial.groupNumber) : '',
  }
}

export default function SessionForm({
  token,
  offerings,
  halls,
  initial,
  sessionId,
  onSaved,
  onCancel,
}: SessionFormProps) {
  const [values, setValues] = useState<Values>(() => startValues(initial, offerings))
  const [lecturers, setLecturers] = useState<Allocation[]>([])
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [feedback, setFeedback] = useState<Feedback>({ kind: 'none' })
  const [slots, setSlots] = useState<FreeSlot[] | null>(null)
  const [busy, setBusy] = useState(false)

  // Only lecturers allocated to the subject may teach it.
  useEffect(() => {
    if (!values.offeringId) return
    let cancelled = false

    listAllocations(token, values.offeringId)
      .then((found) => {
        if (cancelled) return
        setLecturers(found)
        setValues((v) =>
          found.some((a) => a.lecturerId === v.lecturerId)
            ? v
            : { ...v, lecturerId: found[0]?.lecturerId ?? '' },
        )
      })
      .catch(() => {
        if (!cancelled) setLecturers([])
      })

    return () => {
      cancelled = true
    }
  }, [token, values.offeringId])

  function set<K extends keyof Values>(key: K, value: Values[K]) {
    setValues((v) => ({ ...v, [key]: value }))
    setFeedback({ kind: 'none' })
  }

  function request(): SessionRequest {
    return {
      offeringId: values.offeringId,
      lecturerId: values.lecturerId,
      hallId: values.hallId,
      dayOfWeek: values.dayOfWeek,
      startTime: toApiTime(values.startTime),
      endTime: toApiTime(values.endTime),
      sessionType: values.sessionType,
      recurrence: values.recurrence,
      onceDate: values.recurrence === 'ONCE' && values.onceDate ? values.onceDate : null,
      isOnline: values.isOnline,
      groupNumber: values.groupNumber ? Number(values.groupNumber) : null,
    }
  }

  function showError(error: unknown) {
    if (error instanceof TimetableApiError) {
      setFieldErrors(error.fieldErrors)
      setFeedback({
        kind: 'error',
        message: error.message,
        clashes: error.clashes,
        warnings: error.warnings,
      })
    } else {
      setFeedback({ kind: 'error', message: 'Something went wrong.', clashes: [], warnings: [] })
    }
  }

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setFieldErrors({})
    try {
      await action()
    } catch (error) {
      showError(error)
    } finally {
      setBusy(false)
    }
  }

  function handleCheck() {
    void run(async () => {
      setFeedback({ kind: 'checked', result: await validateSession(token, request()) })
    })
  }

  function handleFindTimes() {
    void run(async () => {
      setSlots(
        await findFreeSlots(token, {
          offeringId: values.offeringId,
          lecturerId: values.lecturerId,
          minutes: minutesBetween(values.startTime, values.endTime),
          sessionType: values.sessionType,
          groupNumber: values.groupNumber ? Number(values.groupNumber) : null,
          isOnline: values.isOnline,
        }),
      )
    })
  }

  function pickSlot(slot: FreeSlot) {
    setValues((v) => ({
      ...v,
      dayOfWeek: slot.dayOfWeek,
      startTime: toInputTime(slot.startTime),
      endTime: toInputTime(slot.endTime),
      hallId: slot.hallId,
    }))
    setSlots(null)
    setFeedback({ kind: 'none' })
  }

  function handleSubmit(event: FormEvent) {
    event.preventDefault()
    void run(async () => {
      const saved = sessionId
        ? await updateSession(token, sessionId, request())
        : await createSession(token, request())
      onSaved(saved)
    })
  }

  const errorFor = (field: string) =>
    fieldErrors[field]?.map((message) => (
      <span key={message} className="coord-field-error">
        {message}
      </span>
    ))

  const selectedOffering = offerings.find((o) => o.id === values.offeringId)

  return (
    <form
      className="coord-card coord-form"
      aria-label={sessionId ? 'Edit session' : 'Add session'}
      onSubmit={handleSubmit}
    >
      <h2 className="coord-card-title">{sessionId ? 'Edit session' : 'Add session'}</h2>

      <div className="coord-form-grid">
        <label className="coord-field">
          <span>Subject</span>
          <select
            value={values.offeringId}
            disabled={Boolean(sessionId)}
            onChange={(e) => set('offeringId', e.target.value)}
          >
            {offerings.map((o) => (
              <option key={o.id} value={o.id}>
                {o.subjectCode} · {o.subjectName}
              </option>
            ))}
          </select>
          {errorFor('OfferingId')}
        </label>

        <label className="coord-field">
          <span>Lecturer</span>
          <select value={values.lecturerId} onChange={(e) => set('lecturerId', e.target.value)}>
            {lecturers.length === 0 && <option value="">No lecturer allocated</option>}
            {lecturers.map((a) => (
              <option key={a.lecturerId} value={a.lecturerId}>
                {a.lecturerName}
                {a.role === 'ASSISTANT' ? ' (assistant)' : ''}
              </option>
            ))}
          </select>
          {errorFor('LecturerId')}
        </label>

        <label className="coord-field">
          <span>Hall</span>
          <select value={values.hallId} onChange={(e) => set('hallId', e.target.value)}>
            <option value="">Choose a hall</option>
            {halls.map((h) => (
              <option key={h.id} value={h.id}>
                {h.name} · {h.capacity} seats
              </option>
            ))}
          </select>
          {errorFor('HallId')}
        </label>

        <label className="coord-field">
          <span>Day</span>
          <select
            value={values.dayOfWeek}
            onChange={(e) => set('dayOfWeek', e.target.value as Weekday)}
          >
            {weekdays.map((d) => (
              <option key={d} value={d}>
                {dayLabels[d]}
              </option>
            ))}
          </select>
          {errorFor('DayOfWeek')}
        </label>

        <label className="coord-field">
          <span>Starts</span>
          <input
            type="time"
            step={900}
            value={values.startTime}
            onChange={(e) => set('startTime', e.target.value)}
          />
          {errorFor('StartTime')}
        </label>

        <label className="coord-field">
          <span>Ends</span>
          <input
            type="time"
            step={900}
            value={values.endTime}
            onChange={(e) => set('endTime', e.target.value)}
          />
          {errorFor('EndTime')}
        </label>

        <label className="coord-field">
          <span>Type</span>
          <select
            value={values.sessionType}
            onChange={(e) => set('sessionType', e.target.value as SessionType)}
          >
            {(Object.keys(typeLabels) as SessionType[]).map((t) => (
              <option key={t} value={t}>
                {typeLabels[t]}
              </option>
            ))}
          </select>
        </label>

        <label className="coord-field">
          <span>Repeats</span>
          <select
            value={values.recurrence}
            onChange={(e) => set('recurrence', e.target.value as Recurrence)}
          >
            {(Object.keys(recurrenceLabels) as Recurrence[]).map((r) => (
              <option key={r} value={r}>
                {recurrenceLabels[r]}
              </option>
            ))}
          </select>
        </label>

        {values.recurrence === 'ONCE' && (
          <label className="coord-field">
            <span>Date</span>
            <input
              type="date"
              value={values.onceDate}
              onChange={(e) => set('onceDate', e.target.value)}
            />
            {errorFor('OnceDate')}
          </label>
        )}

        <label className="coord-field">
          <span>Group (blank for the whole batch)</span>
          <input
            type="number"
            min={1}
            max={20}
            value={values.groupNumber}
            onChange={(e) => set('groupNumber', e.target.value)}
          />
          {errorFor('GroupNumber')}
        </label>

        <label className="coord-field coord-field-check">
          <input
            type="checkbox"
            checked={values.isOnline}
            onChange={(e) => set('isOnline', e.target.checked)}
          />
          <span>Online class</span>
        </label>
      </div>

      {selectedOffering && (
        <p className="coord-muted">
          {selectedOffering.batchName} · {selectedOffering.expectedStudents} students expected
        </p>
      )}

      <div className="coord-actions">
        <button type="submit" className="coord-button-primary" disabled={busy}>
          {sessionId ? 'Save changes' : 'Save session'}
        </button>
        <button type="button" className="coord-button" disabled={busy} onClick={handleCheck}>
          Check for clashes
        </button>
        <button type="button" className="coord-button" disabled={busy} onClick={handleFindTimes}>
          Find a free time
        </button>
        <button type="button" className="coord-button" onClick={onCancel}>
          Cancel
        </button>
      </div>

      <FeedbackBox feedback={feedback} />

      {slots && (
        <section aria-label="Free times">
          <h3 className="coord-card-title">Free times</h3>
          {slots.length === 0 ? (
            <p className="coord-muted">
              No free time with a suitable hall was found for this length.
            </p>
          ) : (
            <ul className="coord-slots">
              {slots.map((slot) => (
                <li key={`${slot.dayOfWeek}-${slot.startTime}`} className="coord-slot">
                  <span>
                    <strong>
                      {dayLabels[slot.dayOfWeek]} {toInputTime(slot.startTime)}–
                      {toInputTime(slot.endTime)}
                    </strong>{' '}
                    in {slot.hallName} · {slot.reasons.join(', ')}
                  </span>
                  <button type="button" className="coord-button" onClick={() => pickSlot(slot)}>
                    Use this time
                  </button>
                </li>
              ))}
            </ul>
          )}
        </section>
      )}
    </form>
  )
}

function ItemList({ items }: { items: ClashItem[] }) {
  return (
    <ul>
      {items.map((item, i) => (
        <li key={`${item.code}-${item.date}-${i}`}>
          {shortDate(item.date)}: {item.message}
        </li>
      ))}
    </ul>
  )
}

function FeedbackBox({ feedback }: { feedback: Feedback }) {
  if (feedback.kind === 'checked') {
    const { result } = feedback
    return (
      <div role="status" className="coord-page">
        {result.hasHardClashes ? (
          <div className="coord-error">
            This session clashes and cannot be saved:
            <ItemList items={result.hardClashes} />
          </div>
        ) : (
          <p className="coord-success">
            No clashes. Saving would create {result.classCount} class
            {result.classCount === 1 ? '' : 'es'}.
          </p>
        )}
        {result.warnings.length > 0 && (
          <div className="coord-warning-box">
            Warnings (you can still save):
            <ItemList items={result.warnings} />
          </div>
        )}
      </div>
    )
  }

  if (feedback.kind === 'error') {
    return (
      <div role="alert" className="coord-error">
        {feedback.message}
        {feedback.clashes.length > 0 && <ItemList items={feedback.clashes} />}
      </div>
    )
  }

  return null
}
