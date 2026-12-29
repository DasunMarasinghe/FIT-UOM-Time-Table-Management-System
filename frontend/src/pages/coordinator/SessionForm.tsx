import { useEffect, useId, useState } from 'react'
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
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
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
  /** Called once the session is saved; the dialog stays open on "Session saved" until closed. */
  onSaved: (saved: SessionSaved) => void
  onClose: () => void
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

/** The dialog's steps, as in Figma 03A and its "Support / 03" frames. */
type Step =
  | { kind: 'form' }
  | { kind: 'passed'; check: ClashCheck }
  | { kind: 'blocked'; message: string; clashes: ClashItem[] }
  | { kind: 'saved'; saved: SessionSaved }

const checks = 'Batch, lecturer, allocation, availability, hall occupancy and capacity all pass.'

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

/** "IN2101 now runs on Mondays 10:30–12:30: 13 classes." */
function savedText({ session: s }: SessionSaved) {
  const time = `${toInputTime(s.startTime)}–${toInputTime(s.endTime)}`
  const when =
    s.recurrence === 'ONCE' && s.onceDate
      ? `runs once on ${shortDate(s.onceDate)} ${time}`
      : `now runs on ${dayLabels[s.dayOfWeek]}s ${time}${s.recurrence === 'WEEKLY' ? '' : ` (${recurrenceLabels[s.recurrence].toLowerCase()})`}`
  return `${s.subjectCode} ${when}: ${s.classCount} ${s.classCount === 1 ? 'class' : 'classes'}. Affected users are notified.`
}

/** Figma 03A "Add Timetable Session": fill in, check, then save, in one dialog. */
export default function SessionForm({
  token,
  offerings,
  halls,
  initial,
  sessionId,
  onSaved,
  onClose,
}: SessionFormProps) {
  const [values, setValues] = useState<Values>(() => startValues(initial, offerings))
  const [lecturers, setLecturers] = useState<Allocation[]>([])
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [step, setStep] = useState<Step>({ kind: 'form' })
  const [slots, setSlots] = useState<FreeSlot[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [moreOpen, setMoreOpen] = useState(
    () => values.sessionType !== 'LECTURE' || values.groupNumber !== '' || values.isOnline,
  )
  const timeLabelId = useId()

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

  /** A clash shows "Session cannot be saved"; anything else goes back to the form. */
  function showError(error: unknown) {
    if (error instanceof TimetableApiError && error.clashes.length > 0) {
      setStep({ kind: 'blocked', message: error.message, clashes: error.clashes })
      return
    }
    setStep({ kind: 'form' })
    if (error instanceof TimetableApiError && Object.keys(error.fieldErrors).length > 0) {
      setFieldErrors(error.fieldErrors)
      setFormError('Check the highlighted fields.')
    } else {
      setFormError(error instanceof Error ? error.message : 'Something went wrong.')
    }
  }

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setFieldErrors({})
    setFormError(null)
    try {
      await action()
    } catch (error) {
      showError(error)
    } finally {
      setBusy(false)
    }
  }

  function handleCheck(event: FormEvent) {
    event.preventDefault()
    void run(async () => {
      const check = await validateSession(token, request())
      setStep(
        check.hasHardClashes
          ? { kind: 'blocked', message: check.hardClashes[0]?.message ?? 'This session clashes.', clashes: check.hardClashes }
          : { kind: 'passed', check },
      )
    })
  }

  function handleSave() {
    void run(async () => {
      const saved = sessionId
        ? await updateSession(token, sessionId, request())
        : await createSession(token, request())
      setStep({ kind: 'saved', saved })
      onSaved(saved)
    })
  }

  function handleFindTimes() {
    void run(async () => {
      const found = await findFreeSlots(token, {
        offeringId: values.offeringId,
        lecturerId: values.lecturerId,
        minutes: minutesBetween(values.startTime, values.endTime),
        sessionType: values.sessionType,
        groupNumber: values.groupNumber ? Number(values.groupNumber) : null,
        isOnline: values.isOnline,
      })
      setSlots(found)
      setStep({ kind: 'form' })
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
  }

  const errorFor = (field: string) => fieldErrors[field]?.join(' ')
  const selectedOffering = offerings.find((o) => o.id === values.offeringId)

  if (step.kind === 'passed') {
    const { check } = step
    const classes = `${check.classCount} ${check.classCount === 1 ? 'class' : 'classes'}`
    return (
      <Dialog
        title="Session validation passed"
        description={`${checks} Saving ${sessionId ? 'updates the session to' : 'creates'} ${classes}.`}
        onClose={onClose}
      >
        {formError && (
          <p role="alert" className="coord-error">
            {formError}
          </p>
        )}
        {check.warnings.length > 0 && (
          <div className="coord-warning-box">
            Warnings (you can still save):
            <ClashList items={check.warnings} />
          </div>
        )}
        <div className="coord-dialog-buttons">
          <button type="button" className="coord-button-primary" disabled={busy} onClick={handleSave}>
            Save session
          </button>
          <button type="button" className="coord-button" onClick={() => setStep({ kind: 'form' })}>
            Back
          </button>
        </div>
      </Dialog>
    )
  }

  if (step.kind === 'blocked') {
    return (
      <Dialog
        title="Session cannot be saved"
        description={`${step.message} Choose another free slot; invalid sessions cannot be saved.`}
        onClose={onClose}
      >
        {step.clashes.length > 1 && (
          <div role="alert" className="coord-error">
            Every clash:
            <ClashList items={step.clashes} />
          </div>
        )}
        <div className="coord-dialog-buttons">
          <button type="button" className="coord-button-primary" disabled={busy} onClick={handleFindTimes}>
            Find another slot
          </button>
          <button type="button" className="coord-button" onClick={() => setStep({ kind: 'form' })}>
            Back to session
          </button>
        </div>
      </Dialog>
    )
  }

  if (step.kind === 'saved') {
    return (
      <Dialog title="Session saved" description={savedText(step.saved)} onClose={onClose}>
        {step.saved.warnings.length > 0 && (
          <div className="coord-warning-box">
            Saved with warnings:
            <ClashList items={step.saved.warnings} />
          </div>
        )}
        <div className="coord-dialog-buttons">
          <button type="button" className="coord-button-primary" onClick={onClose}>
            Close
          </button>
        </div>
      </Dialog>
    )
  }

  const title = sessionId ? 'Edit Timetable Session' : 'Add Timetable Session'

  return (
    <Dialog title={title} description="Choose the batch, lecturer, hall and recurring slot." onClose={onClose}>
      <form aria-label={title} onSubmit={handleCheck} noValidate>
        {formError && (
          <p role="alert" className="coord-error">
            {formError}
          </p>
        )}

        <Field required label="Subject / Batch" error={errorFor('OfferingId')}>
          {(input) => (
            <select
              {...input}
              value={values.offeringId}
              disabled={Boolean(sessionId)}
              onChange={(e) => set('offeringId', e.target.value)}
            >
              {offerings.map((o) => (
                <option key={o.id} value={o.id}>
                  {o.subjectCode} · {o.subjectName} / {o.batchName}
                </option>
              ))}
            </select>
          )}
        </Field>

        <Field required label="Lecturer" error={errorFor('LecturerId')}>
          {(input) => (
            <select {...input} value={values.lecturerId} onChange={(e) => set('lecturerId', e.target.value)}>
              {lecturers.length === 0 && <option value="">No lecturer allocated</option>}
              {lecturers.map((a) => (
                <option key={a.lecturerId} value={a.lecturerId}>
                  {a.lecturerName}
                  {a.role === 'ASSISTANT' ? ' (assistant)' : ''}
                </option>
              ))}
            </select>
          )}
        </Field>

        <Field required label="Hall" error={errorFor('HallId')}>
          {(input) => (
            <select {...input} value={values.hallId} onChange={(e) => set('hallId', e.target.value)}>
              <option value="">Choose a hall</option>
              {halls.map((h) => (
                <option key={h.id} value={h.id}>
                  {h.name} · {h.capacity} seats
                </option>
              ))}
            </select>
          )}
        </Field>
        {selectedOffering && (
          <p className="coord-muted">{selectedOffering.expectedStudents} students expected</p>
        )}

        <div role="group" aria-labelledby={timeLabelId} className="coord-dialog-group">
          <span id={timeLabelId} className="coord-dialog-group-label">
            Day and time
          </span>
          <div className="coord-dialog-row">
            <Field required label="Day" error={errorFor('DayOfWeek')}>
              {(input) => (
                <select
                  {...input}
                  value={values.dayOfWeek}
                  onChange={(e) => set('dayOfWeek', e.target.value as Weekday)}
                >
                  {weekdays.map((d) => (
                    <option key={d} value={d}>
                      {dayLabels[d]}
                    </option>
                  ))}
                </select>
              )}
            </Field>
            <Field required label="Starts" error={errorFor('StartTime')}>
              {(input) => (
                <input
                  {...input}
                  type="time"
                  step={900}
                  value={values.startTime}
                  onChange={(e) => set('startTime', e.target.value)}
                />
              )}
            </Field>
            <Field required label="Ends" error={errorFor('EndTime')}>
              {(input) => (
                <input
                  {...input}
                  type="time"
                  step={900}
                  value={values.endTime}
                  onChange={(e) => set('endTime', e.target.value)}
                />
              )}
            </Field>
          </div>
        </div>

        <Field required label="Recurrence">
          {(input) => (
            <select
              {...input}
              value={values.recurrence}
              onChange={(e) => set('recurrence', e.target.value as Recurrence)}
            >
              {(Object.keys(recurrenceLabels) as Recurrence[]).map((r) => (
                <option key={r} value={r}>
                  {recurrenceLabels[r]}
                </option>
              ))}
            </select>
          )}
        </Field>

        {values.recurrence === 'ONCE' && (
          <Field required label="Date" error={errorFor('OnceDate')}>
            {(input) => (
              <input
                {...input}
                type="date"
                value={values.onceDate}
                onChange={(e) => set('onceDate', e.target.value)}
              />
            )}
          </Field>
        )}

        <details
          className="coord-dialog-more"
          open={moreOpen || Boolean(errorFor('GroupNumber'))}
          onToggle={(e) => setMoreOpen(e.currentTarget.open)}
        >
          <summary>More options: type, group, online</summary>
          <div className="coord-dialog-body">
            <Field required label="Type">
              {(input) => (
                <select
                  {...input}
                  value={values.sessionType}
                  onChange={(e) => set('sessionType', e.target.value as SessionType)}
                >
                  {(Object.keys(typeLabels) as SessionType[]).map((t) => (
                    <option key={t} value={t}>
                      {typeLabels[t]}
                    </option>
                  ))}
                </select>
              )}
            </Field>
            <Field label="Group (blank for the whole batch)" error={errorFor('GroupNumber')}>
              {(input) => (
                <input
                  {...input}
                  type="number"
                  min={1}
                  max={20}
                  value={values.groupNumber}
                  onChange={(e) => set('groupNumber', e.target.value)}
                />
              )}
            </Field>
            <label className="coord-field coord-field-check">
              <input
                type="checkbox"
                checked={values.isOnline}
                onChange={(e) => set('isOnline', e.target.checked)}
              />
              <span>Online class</span>
            </label>
          </div>
        </details>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Check session
          </button>
          <button type="button" className="coord-button" disabled={busy} onClick={handleFindTimes}>
            Find a free time
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>

        {slots && (
          <section aria-label="Free times" className="coord-dialog-body">
            <h3 className="coord-card-title">Free times</h3>
            {slots.length === 0 ? (
              <p className="coord-muted">No free time with a suitable hall was found for this length.</p>
            ) : (
              <ul className="coord-slots">
                {slots.map((slot) => (
                  <li key={`${slot.dayOfWeek}-${slot.startTime}-${slot.hallId}`} className="coord-slot">
                    <span>
                      <strong>
                        {dayLabels[slot.dayOfWeek]} {toInputTime(slot.startTime)}–{toInputTime(slot.endTime)}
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
    </Dialog>
  )
}

function ClashList({ items }: { items: ClashItem[] }) {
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
