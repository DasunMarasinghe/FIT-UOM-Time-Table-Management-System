import { useState } from 'react'
import type { FormEvent } from 'react'
import { TimetableApiError, relocateClass, rescheduleClass } from '../../services/timetableService'
import type { ClashItem, Hall, Semester, Session } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { hhmm, shortDate } from '../student/studentDates'
import { toApiTime, toInputTime } from './coordinatorText'
import useSessionClasses, { classDateLabel } from './useSessionClasses'
import { REASON_MAX_LENGTH } from '../../constants/limits'

interface MoveClassDialogProps {
  token: string
  semester: Semester
  session: Session
  halls: Hall[]
  /** Reschedule: a new date or time (and maybe hall). Relocate: another hall, same time. */
  mode: 'reschedule' | 'relocate'
  onDone: (message: string) => void
  onClose: () => void
}

type Errors = Partial<Record<'class' | 'date' | 'startTime' | 'endTime' | 'hallId' | 'reason' | 'form', string>>

const titles = { reschedule: 'Reschedule a class', relocate: 'Relocate a class' }
const descriptions = {
  reschedule: 'Move one class of this session to another date or time. Students and the lecturer are told why.',
  relocate: 'Move one class of this session to another hall at the same time. Students and the lecturer are told why.',
}

/** Figma 03 "Reschedule" and "Relocate": change one dated class, not the weekly session. */
export default function MoveClassDialog({ token, semester, session, halls, mode, onDone, onClose }: MoveClassDialogProps) {
  const { classes, loading, error: loadError } = useSessionClasses(token, semester, session.id)
  const [classId, setClassId] = useState('')
  const [date, setDate] = useState('')
  const [startTime, setStartTime] = useState(toInputTime(session.startTime))
  const [endTime, setEndTime] = useState(toInputTime(session.endTime))
  const [hallId, setHallId] = useState('')
  const [reason, setReason] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [clashes, setClashes] = useState<ClashItem[]>([])
  const [busy, setBusy] = useState(false)

  // The first coming class is chosen until another is picked; the new date starts as its date.
  const chosen = classes.find((c) => c.id === classId) ?? classes[0]
  const newDate = date || chosen?.date || ''
  const otherHalls = halls.filter((h) => h.id !== session.hallId)

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Errors = {
      class: chosen ? undefined : 'Choose a class.',
      reason: reason.trim() ? undefined : 'Give a reason; students will see it.',
      hallId: mode === 'relocate' && !hallId ? 'Choose the new hall.' : undefined,
      endTime: mode === 'reschedule' && endTime <= startTime ? 'The class must end after it starts.' : undefined,
    }
    setErrors(found)
    setClashes([])
    if (Object.values(found).some(Boolean) || !chosen) return

    setBusy(true)
    try {
      const hall = halls.find((h) => h.id === hallId)
      if (mode === 'reschedule') {
        await rescheduleClass(token, chosen.id, {
          date: newDate,
          startTime: toApiTime(startTime),
          endTime: toApiTime(endTime),
          ...(hallId ? { hallId } : {}),
          reason: reason.trim(),
        })
        onDone(
          `Moved ${session.subjectCode} from ${shortDate(chosen.date)} ${hhmm(chosen.startTime)} to ` +
            `${shortDate(newDate)} ${startTime}–${endTime}${hall ? ` in ${hall.name}` : ''}. ` +
            `${session.batchName} and the lecturer were told.`,
        )
      } else {
        await relocateClass(token, chosen.id, { hallId, reason: reason.trim() })
        onDone(
          `Moved ${session.subjectCode} on ${shortDate(chosen.date)} to ${hall?.name ?? 'the new hall'}. ` +
            `${session.batchName} and the lecturer were told.`,
        )
      }
    } catch (e) {
      setBusy(false)
      if (e instanceof TimetableApiError) {
        const field = (name: string) => e.fieldErrors[name]?.[0]
        const fields: Errors = {
          date: field('Date'),
          startTime: field('StartTime'),
          endTime: field('EndTime'),
          hallId: field('HallId'),
          reason: field('Reason'),
        }
        const anyField = Object.values(fields).some(Boolean)
        setErrors(anyField ? fields : { form: e.message })
        setClashes(e.clashes)
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  return (
    <Dialog title={titles[mode]} description={descriptions[mode]} onClose={onClose}>
      <form onSubmit={(e) => void save(e)} noValidate aria-label={titles[mode]}>
        {errors.form && (
          <div role="alert" className="coord-error">
            {errors.form}
            {clashes.length > 1 && (
              <ul>
                {clashes.map((c, i) => (
                  <li key={`${c.code}-${i}`}>{c.message}</li>
                ))}
              </ul>
            )}
          </div>
        )}

        <Field required label="Class" error={errors.class}>
          {(input) => (
            <select {...input} value={chosen?.id ?? ''} onChange={(e) => setClassId(e.target.value)}>
              {loading && <option value="">Loading classes…</option>}
              {!loading && classes.length === 0 && <option value="">No coming classes</option>}
              {classes.map((c) => (
                <option key={c.id} value={c.id}>
                  {classDateLabel(c)}
                </option>
              ))}
            </select>
          )}
        </Field>
        {loadError && <p className="coord-error">{loadError}</p>}

        {mode === 'reschedule' && (
          <>
            <Field required label="New date" error={errors.date}>
              {(input) => (
                <input
                  {...input}
                  type="date"
                  min={semester.startDate}
                  max={semester.endDate}
                  value={newDate}
                  onChange={(e) => setDate(e.target.value)}
                />
              )}
            </Field>
            <div className="coord-dialog-row">
              <Field required label="Starts" error={errors.startTime}>
                {(input) => (
                  <input
                    {...input}
                    type="time"
                    step={900}
                    value={startTime}
                    onChange={(e) => setStartTime(e.target.value)}
                  />
                )}
              </Field>
              <Field required label="Ends" error={errors.endTime}>
                {(input) => (
                  <input
                    {...input}
                    type="time"
                    step={900}
                    value={endTime}
                    onChange={(e) => setEndTime(e.target.value)}
                  />
                )}
              </Field>
            </div>
          </>
        )}

        <Field required label={mode === 'reschedule' ? 'Hall' : 'New hall'} error={errors.hallId}>
          {(input) => (
            <select {...input} value={hallId} onChange={(e) => setHallId(e.target.value)}>
              <option value="">
                {mode === 'reschedule' ? `Keep ${session.hallName}` : 'Choose a hall'}
              </option>
              {otherHalls.map((h) => (
                <option key={h.id} value={h.id}>
                  {h.name} · {h.capacity} seats
                </option>
              ))}
            </select>
          )}
        </Field>

        <Field required label="Reason" error={errors.reason}>
          {(input) => (
            <input
              {...input}
              maxLength={REASON_MAX_LENGTH}
              placeholder={mode === 'reschedule' ? 'Lecturer at a conference' : 'Projector repair'}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          )}
        </Field>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            {mode === 'reschedule' ? 'Reschedule class' : 'Relocate class'}
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Back
          </button>
        </div>
      </form>
    </Dialog>
  )
}
