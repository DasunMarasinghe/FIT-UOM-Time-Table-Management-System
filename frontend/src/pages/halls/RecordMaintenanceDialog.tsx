import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import type { HallState } from '../../services/hallDashboardService'
import { createMaintenance } from '../../services/hallsService'
import type { Maintenance } from '../../services/hallsService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { sriLankaInstant } from './hallsText'
import { REASON_MAX_LENGTH } from '../../constants/limits'

interface RecordMaintenanceDialogProps {
  token: string
  /** The halls that can be closed. */
  halls: HallState[]
  /** A hall chosen in advance, e.g. when opened from a hall's own page. */
  hallId?: string
  onDone: (recorded: Maintenance) => void
  onClose: () => void
}

type Errors = Partial<Record<'hall' | 'from' | 'to' | 'reason' | 'form', string>>

/** Figma 24 "Record maintenance": which hall, from when to when, and why. Times are Sri Lanka time. */
export default function RecordMaintenanceDialog({
  token,
  halls,
  hallId: presetHall,
  onDone,
  onClose,
}: RecordMaintenanceDialogProps) {
  const [hallId, setHallId] = useState(presetHall ?? '')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [reason, setReason] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Errors = {}
    if (!hallId) found.hall = 'Choose a hall.'
    if (!from) found.from = 'Choose when the maintenance starts.'
    if (!to) found.to = 'Choose when the maintenance ends.'
    else if (from && to <= from) found.to = 'The end must be after the start.'
    if (!reason.trim()) found.reason = 'Say why the hall is closed.'
    else if (reason.trim().length > 500) found.reason = 'The reason can have at most 500 characters.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    try {
      const recorded = await createMaintenance(token, {
        hallId,
        startsAt: sriLankaInstant(from),
        endsAt: sriLankaInstant(to),
        reason: reason.trim(),
      })
      onDone(recorded)
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          hall: e.fieldError('hallId'),
          from: e.fieldError('startsAt'),
          to: e.fieldError('endsAt'),
          reason: e.fieldError('reason'),
          form: Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  return (
    <Dialog
      title="Record maintenance"
      description="The hall cannot be used while it is closed. Classes already planned in it are listed afterwards, so they can be moved."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Record maintenance">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Hall" error={errors.hall}>
          {(input) => (
            <select {...input} value={hallId} onChange={(e) => setHallId(e.target.value)}>
              <option value="">Choose a hall</option>
              {halls.map((h) => (
                <option key={h.hallId} value={h.hallId}>
                  {h.name} · {h.buildingName}
                </option>
              ))}
            </select>
          )}
        </Field>

        <div className="coord-form-grid">
          <Field required label="From" error={errors.from}>
            {(input) => (
              <input {...input} type="datetime-local" value={from} onChange={(e) => setFrom(e.target.value)} />
            )}
          </Field>
          <Field required label="To" error={errors.to}>
            {(input) => (
              <input {...input} type="datetime-local" value={to} onChange={(e) => setTo(e.target.value)} />
            )}
          </Field>
        </div>

        <Field required label="Reason" error={errors.reason}>
          {(input) => (
            <input
              {...input}
              maxLength={REASON_MAX_LENGTH}
              placeholder="Projector maintenance"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          )}
        </Field>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Record maintenance
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
