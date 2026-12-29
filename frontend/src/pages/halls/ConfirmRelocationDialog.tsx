import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { suggestHalls } from '../../services/hallsService'
import type { HallSuggestion } from '../../services/hallsService'
import type { MyClass } from '../../services/meService'
import { TimetableApiError, relocateClass } from '../../services/timetableService'
import type { ClashItem } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { classType } from '../lecturer/classText'
import { hhmm, longDay, shortDate } from '../student/studentDates'
import { REASON_MAX_LENGTH } from '../../constants/limits'

interface ConfirmRelocationDialogProps {
  token: string
  /** The class to move. */
  cls: MyClass
  onDone: (message: string) => void
  onClose: () => void
}

type Errors = Partial<Record<'hall' | 'reason' | 'form', string>>

/** The halls loaded for one class, so an answer for another class is ignored. */
interface Loaded {
  occurrenceId: string
  halls: HallSuggestion[] | null
  error: string | null
}

const seats = (h: HallSuggestion) =>
  `${h.capacity} seats, ${h.spareSeats} spare${h.sameBuildingAsPreviousClass ? ', same building as the previous class' : ''}`

/** Figma 32 "Confirm relocation": the class, a free hall (best fit first), the unchanged time and why. */
export default function ConfirmRelocationDialog({ token, cls, onDone, onClose }: ConfirmRelocationDialogProps) {
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [hallId, setHallId] = useState('')
  const [reason, setReason] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [clashes, setClashes] = useState<ClashItem[]>([])
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let cancelled = false
    suggestHalls(token, {
      date: cls.date,
      startTime: cls.startTime,
      endTime: cls.endTime,
      batchId: cls.batchId,
      sessionType: cls.sessionType,
      excludeOccurrenceId: cls.occurrenceId,
    })
      .then((found) => {
        if (cancelled) return
        // The class's own hall is free for it (it is left out of the search), but moving there is no move.
        const others = found.filter((h) => h.hallName !== cls.hallName)
        setLoaded({ occurrenceId: cls.occurrenceId, halls: others, error: null })
        setHallId((current) => current || others[0]?.hallId || '')
      })
      .catch((e: Error) => {
        if (!cancelled) setLoaded({ occurrenceId: cls.occurrenceId, halls: null, error: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token, cls])

  const current = loaded?.occurrenceId === cls.occurrenceId ? loaded : null
  const halls = current?.halls ?? []
  const chosen = halls.find((h) => h.hallId === hallId)

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Errors = {
      hall: hallId ? undefined : 'Choose the new hall.',
      reason: reason.trim() ? undefined : 'Give a reason; students and the lecturer will see it.',
    }
    setErrors(found)
    setClashes([])
    if (found.hall || found.reason) return

    setBusy(true)
    try {
      await relocateClass(token, cls.occurrenceId, { hallId, reason: reason.trim() })
      onDone(
        `Moved ${cls.subjectCode} on ${shortDate(cls.date)}, ${hhmm(cls.startTime)}, from ${cls.hallName} to ` +
          `${chosen?.hallName ?? 'the new hall'}. ${cls.batchName} and the lecturer were told.`,
      )
    } catch (e) {
      setBusy(false)
      if (e instanceof TimetableApiError) {
        const field = (name: string) => e.fieldErrors[name]?.[0]
        const fields: Errors = { hall: field('HallId'), reason: field('Reason') }
        setErrors(fields.hall || fields.reason ? fields : { form: e.message })
        setClashes(e.clashes)
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  return (
    <Dialog
      title="Confirm relocation"
      description="The class keeps its time and moves to another hall. Students and the lecturer are told why."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Confirm relocation">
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

        <Field label="Session">
          {(input) => (
            <input
              {...input}
              readOnly
              value={`${cls.subjectCode} · ${cls.batchName} · ${classType(cls)} · now in ${cls.hallName}`}
            />
          )}
        </Field>

        <Field required label="New hall" error={errors.hall}>
          {(input) => (
            <select {...input} value={hallId} disabled={!current || halls.length === 0} onChange={(e) => setHallId(e.target.value)}>
              {!current && <option value="">Looking for free halls…</option>}
              {current && halls.length === 0 && <option value="">No other hall is free then</option>}
              {halls.map((h) => (
                <option key={h.hallId} value={h.hallId}>
                  {h.hallName} · {h.buildingName}
                </option>
              ))}
            </select>
          )}
        </Field>
        {current?.error && <p className="coord-error">{current.error}</p>}
        {chosen && <p className="coord-muted">{seats(chosen)}.</p>}
        {current && !current.error && halls.length === 0 && (
          <p className="coord-warning-box">
            No other hall is big enough, open and free at this time. Ask the coordinator to move the class to
            another time.
          </p>
        )}

        <Field label="Time">
          {(input) => (
            <input
              {...input}
              readOnly
              value={`${longDay(cls.date)} · ${hhmm(cls.startTime)}–${hhmm(cls.endTime)} (unchanged)`}
            />
          )}
        </Field>

        <Field required label="Reason" error={errors.reason}>
          {(input) => (
            <input
              {...input}
              maxLength={REASON_MAX_LENGTH}
              placeholder="Projector is being repaired"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          )}
        </Field>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy || halls.length === 0}>
            Confirm relocation
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
