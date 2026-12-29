import { useState } from 'react'
import type { FormEvent } from 'react'
import type { Day } from '../../services/allocationService'
import { ApiError } from '../../services/apiClient'
import { addHallAvailability, updateHallAvailability } from '../../services/hallsService'
import type { Hall, HallAvailability } from '../../services/hallsService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { dayLabels, dayOrder } from './hallsText'

interface HallAvailabilityDialogProps {
  token: string
  hall: Hall
  /** Set when editing one window. */
  record?: HallAvailability
  onDone: (message: string) => void
  onClose: () => void
}

type Errors = Partial<Record<'day' | 'start' | 'end' | 'dates' | 'form', string>>

const hm = (time: string) => time.slice(0, 5)
const toApi = (time: string) => (time.length === 5 ? `${time}:00` : time)

/** Figma 36 "Set hall availability": a weekday, the hours, open or closed, and the dates it applies. */
export default function HallAvailabilityDialog({ token, hall, record, onDone, onClose }: HallAvailabilityDialogProps) {
  const editing = Boolean(record)
  const [day, setDay] = useState<Day>(record?.dayOfWeek ?? 'MONDAY')
  const [start, setStart] = useState(record ? hm(record.startTime) : '08:15')
  const [end, setEnd] = useState(record ? hm(record.endTime) : '19:30')
  const [available, setAvailable] = useState(record?.available ?? true)
  const [from, setFrom] = useState(record?.effectiveFrom ?? '')
  const [to, setTo] = useState(record?.effectiveTo ?? '')
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Errors = {}
    if (!start) found.start = 'Choose a start time.'
    if (!end) found.end = 'Choose an end time.'
    else if (start && end <= start) found.end = 'The end time must be after the start time.'
    if (from && to && to < from) found.dates = 'The last date must be on or after the first date.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = {
      dayOfWeek: day,
      startTime: toApi(start),
      endTime: toApi(end),
      available,
      effectiveFrom: from || null,
      effectiveTo: to || null,
    }
    try {
      if (record) await updateHallAvailability(token, hall.id, record.id, request)
      else await addHallAvailability(token, hall.id, request)
      onDone(`${editing ? 'Updated' : 'Saved'} ${hall.name}'s ${available ? 'opening hours' : 'closed hours'} for ${dayLabels[day]}.`)
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          start: e.fieldError('startTime'),
          end: e.fieldError('endTime'),
          dates: e.fieldError('effectiveTo') ?? e.fieldError('effectiveFrom'),
          // An overlapping window comes back as one message for the whole form.
          form: Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  return (
    <Dialog
      title="Set hall availability"
      description="Times are Sri Lanka time. A day with no opening hours is open all day."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Set hall availability">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field label="Hall">{(input) => <input {...input} readOnly value={hall.name} />}</Field>

        <div className="coord-form-grid">
          <Field required label="Day" error={errors.day}>
            {(input) => (
              <select {...input} value={day} onChange={(e) => setDay(e.target.value as Day)}>
                {dayOrder.map((d) => (
                  <option key={d} value={d}>
                    {dayLabels[d]}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field required label="Availability">
            {(input) => (
              <select
                {...input}
                value={available ? 'open' : 'closed'}
                onChange={(e) => setAvailable(e.target.value === 'open')}
              >
                <option value="open">Open for classes</option>
                <option value="closed">Closed</option>
              </select>
            )}
          </Field>
        </div>

        <div className="coord-form-grid">
          <Field required label="From" error={errors.start}>
            {(input) => (
              <input {...input} type="time" step={900} value={start} onChange={(e) => setStart(e.target.value)} />
            )}
          </Field>
          <Field required label="Until" error={errors.end}>
            {(input) => (
              <input {...input} type="time" step={900} value={end} onChange={(e) => setEnd(e.target.value)} />
            )}
          </Field>
        </div>

        <div className="coord-form-grid">
          <Field label="Effective from (optional)" error={errors.dates}>
            {(input) => <input {...input} type="date" value={from} onChange={(e) => setFrom(e.target.value)} />}
          </Field>
          <Field label="Effective until (optional)">
            {(input) => <input {...input} type="date" value={to} onChange={(e) => setTo(e.target.value)} />}
          </Field>
        </div>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save availability
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
