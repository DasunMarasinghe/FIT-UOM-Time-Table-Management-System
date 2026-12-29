import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { cancelClass, listClasses } from '../../services/allocationService'
import type { ClassOccurrence } from '../../services/allocationService'
import type { Semester } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { hhmm, shortDate, sriLankaToday } from '../student/studentDates'
import useSessionClasses, { classDateLabel } from './useSessionClasses'
import { REASON_MAX_LENGTH } from '../../constants/limits'

interface CancelClassDialogProps {
  token: string
  semester: Semester
  /** From the timetable builder: list only this weekly session's coming classes. */
  sessionId?: string
  onDone: (message: string) => void
  onClose: () => void
}

interface Loaded {
  date: string
  classes: ClassOccurrence[] | null
  error: string | null
}

const classLabel = (c: ClassOccurrence) =>
  `${hhmm(c.startTime)}–${hhmm(c.endTime)} · ${c.subjectCode}${c.groupNumber !== null ? ` G${c.groupNumber}` : ''} · ` +
  `${c.batchName} · ${c.isOnline ? 'Online' : c.hallName}`

/** Figma 09 "Cancel session": pick a class on a date, give a reason, confirm. */
export default function CancelClassDialog({ token, semester, sessionId, onDone, onClose }: CancelClassDialogProps) {
  const today = sriLankaToday()
  const firstDate = today > semester.startDate && today < semester.endDate ? today : semester.startDate
  const [date, setDate] = useState(firstDate)
  const [classId, setClassId] = useState('')
  const [reason, setReason] = useState('')
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [errors, setErrors] = useState<{ class?: string; reason?: string; form?: string }>({})
  const [busy, setBusy] = useState(false)
  const sessionClasses = useSessionClasses(token, semester, sessionId)

  useEffect(() => {
    if (!date || sessionId) return
    let cancelled = false
    listClasses(token, date, date, semester.id)
      .then((found) => {
        if (cancelled) return
        const classes = found
          .filter((c) => c.status === 'SCHEDULED')
          .sort((a, b) => a.startTime.localeCompare(b.startTime) || a.subjectCode.localeCompare(b.subjectCode))
        setLoaded({ date, classes, error: null })
        setClassId(classes[0]?.id ?? '')
      })
      .catch((e: Error) => {
        if (!cancelled) setLoaded({ date, classes: null, error: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token, date, semester.id, sessionId])

  const current = loaded?.date === date ? loaded : null
  const classes = sessionId ? sessionClasses.classes : (current?.classes ?? [])
  // From the builder, the first coming class is chosen until another is picked.
  const chosen = classes.find((c) => c.id === classId) ?? (sessionId ? classes[0] : undefined)

  async function confirm(event: FormEvent) {
    event.preventDefault()
    const found = {
      class: chosen ? undefined : 'Choose a class.',
      reason: reason.trim() ? undefined : 'Give a reason; students will see it.',
    }
    setErrors(found)
    if (found.class || found.reason || !chosen) return

    setBusy(true)
    try {
      await cancelClass(token, chosen.id, reason.trim())
      onDone(
        `Cancelled ${chosen.subjectCode} on ${shortDate(chosen.date)} at ${hhmm(chosen.startTime)}. ` +
          `${chosen.batchName} and the lecturer were notified.`,
      )
    } catch (e) {
      setBusy(false)
      setErrors(
        e instanceof ApiError && e.fieldError('reason')
          ? { reason: e.fieldError('reason') }
          : { form: (e as Error).message },
      )
    }
  }

  return (
    <Dialog
      title="Cancel session"
      description="A cancellation needs a reason and notifies the affected batch and lecturer."
      onClose={onClose}
    >
      <form onSubmit={(e) => void confirm(e)} noValidate aria-label="Cancel session">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        {sessionId ? (
          <>
            <Field required label="Class" error={errors.class}>
              {(input) => (
                <select {...input} value={chosen?.id ?? ''} onChange={(e) => setClassId(e.target.value)}>
                  {sessionClasses.loading && <option value="">Loading classes…</option>}
                  {!sessionClasses.loading && classes.length === 0 && (
                    <option value="">No coming classes</option>
                  )}
                  {classes.map((c) => (
                    <option key={c.id} value={c.id}>
                      {classDateLabel(c)}
                    </option>
                  ))}
                </select>
              )}
            </Field>
            {sessionClasses.error && <p className="coord-error">{sessionClasses.error}</p>}
          </>
        ) : (
          <>
            <Field required label="Date">
              {(input) => (
                <input
                  {...input}
                  type="date"
                  min={semester.startDate}
                  max={semester.endDate}
                  value={date}
                  onChange={(e) => setDate(e.target.value)}
                />
              )}
            </Field>

            <Field required label="Class" error={errors.class}>
              {(input) => (
                <select {...input} value={classId} onChange={(e) => setClassId(e.target.value)}>
                  {!current && <option value="">Loading classes…</option>}
                  {current && classes.length === 0 && <option value="">No classes on this date</option>}
                  {classes.map((c) => (
                    <option key={c.id} value={c.id}>
                      {classLabel(c)}
                    </option>
                  ))}
                </select>
              )}
            </Field>
            {current?.error && <p className="coord-error">{current.error}</p>}
          </>
        )}

        <Field required label="Reason" error={errors.reason}>
          {(input) => (
            <input
              {...input}
              maxLength={REASON_MAX_LENGTH}
              placeholder="Lecturer unavailable"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          )}
        </Field>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Confirm cancellation
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Keep session
          </button>
        </div>
      </form>
    </Dialog>
  )
}
