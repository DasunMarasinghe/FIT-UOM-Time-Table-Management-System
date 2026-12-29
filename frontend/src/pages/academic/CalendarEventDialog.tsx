import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import {
  createCalendarEvent,
  deleteCalendarEvent,
  formatDate,
  semesterName,
  updateCalendarEvent,
} from '../../services/academicService'
import type { CalendarEvent, CalendarEventType, Semester } from '../../services/academicService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import type { SavedResult } from './SavedDialog'
import { eventTypeLabels } from './academicText'

interface CalendarEventDialogProps {
  token: string
  semester: Semester
  /** Set when editing; a new date otherwise. */
  event?: CalendarEvent
  onDone: (result: SavedResult) => void
  onClose: () => void
}

type FieldName = 'name' | 'startsOn' | 'endsOn'
type Errors = Partial<Record<FieldName | 'form', string>>

/** A holiday, exam week or study week: no classes are created on these dates. */
export default function CalendarEventDialog({ token, semester, event, onDone, onClose }: CalendarEventDialogProps) {
  const [form, setForm] = useState({
    name: event?.name ?? '',
    type: event?.type ?? ('HOLIDAY' as CalendarEventType),
    startsOn: event?.startsOn ?? '',
    endsOn: event?.endsOn ?? '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  function set<K extends keyof typeof form>(field: K, value: (typeof form)[K]) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: undefined, form: undefined }))
  }

  async function save(e: FormEvent) {
    e.preventDefault()
    const found: Errors = {}
    if (!form.name.trim()) found.name = 'Enter a name, e.g. Poya day.'
    if (!form.startsOn) found.startsOn = 'Choose the first date.'
    else if (form.startsOn < semester.startDate || form.startsOn > semester.endDate) {
      found.startsOn = `Choose a date from ${formatDate(semester.startDate)} to ${formatDate(semester.endDate)}.`
    }
    // A one-day holiday can leave the last date empty.
    const endsOn = form.endsOn || form.startsOn
    if (form.startsOn && endsOn < form.startsOn) found.endsOn = 'The last date cannot be before the first date.'
    else if (endsOn > semester.endDate) found.endsOn = `Choose a date up to ${formatDate(semester.endDate)}.`
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { semesterId: semester.id, name: form.name.trim(), type: form.type, startsOn: form.startsOn, endsOn }
    try {
      const saved = event
        ? await updateCalendarEvent(token, event.id, request)
        : await createCalendarEvent(token, request)
      onDone({
        title: 'Date saved',
        message: `${saved.name} is ${event ? 'updated' : 'added'}. No classes are planned on it from now on.`,
      })
    } catch (err) {
      setBusy(false)
      if (err instanceof ApiError) {
        setErrors({
          name: err.fieldError('name'),
          startsOn: err.fieldError('startsOn'),
          endsOn: err.fieldError('endsOn'),
          form: Object.keys(err.fieldErrors).length > 0 ? undefined : err.message,
        })
      } else {
        setErrors({ form: (err as Error).message })
      }
    }
  }

  async function remove() {
    if (!event) return
    if (!window.confirm(`Delete ${event.name}?`)) return
    setBusy(true)
    try {
      await deleteCalendarEvent(token, event.id)
      onDone({ title: 'Date deleted', message: `${event.name} is deleted.` })
    } catch (err) {
      setBusy(false)
      setErrors({ form: (err as Error).message })
    }
  }

  return (
    <Dialog
      title="Manage non-teaching date"
      description={`${semesterName(semester)} runs from ${formatDate(semester.startDate)} to ${formatDate(semester.endDate)}.`}
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage non-teaching date">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <div className="coord-form-grid">
          <Field required label="Name" error={errors.name}>
            {(input) => (
              <input
                {...input}
                value={form.name}
                placeholder="Poya day"
                autoComplete="off"
                onChange={(e) => set('name', e.target.value)}
              />
            )}
          </Field>
          <Field required label="Type">
            {(input) => (
              <select {...input} value={form.type} onChange={(e) => set('type', e.target.value as CalendarEventType)}>
                {(Object.keys(eventTypeLabels) as CalendarEventType[]).map((t) => (
                  <option key={t} value={t}>
                    {eventTypeLabels[t]}
                  </option>
                ))}
              </select>
            )}
          </Field>
        </div>

        <div className="coord-form-grid">
          <Field required label="First date" error={errors.startsOn}>
            {(input) => (
              <input
                {...input}
                type="date"
                min={semester.startDate}
                max={semester.endDate}
                value={form.startsOn}
                onChange={(e) => set('startsOn', e.target.value)}
              />
            )}
          </Field>
          <Field label="Last date" error={errors.endsOn}>
            {(input) => (
              <input
                {...input}
                type="date"
                min={form.startsOn || semester.startDate}
                max={semester.endDate}
                value={form.endsOn}
                onChange={(e) => set('endsOn', e.target.value)}
              />
            )}
          </Field>
        </div>
        <p className="coord-muted">Leave the last date empty for a single day.</p>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save date
          </button>
          {event && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Delete date
            </button>
          )}
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
