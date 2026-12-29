import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { createBatch, deleteBatch, updateBatch } from '../../services/academicService'
import type { Batch, Programme } from '../../services/academicService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import type { SavedResult } from './SavedDialog'
import { MAX_COUNT } from '../../constants/limits'

interface BatchDialogProps {
  token: string
  programmes: Programme[]
  /** Set when editing; a new batch otherwise. */
  batch?: Batch
  onDone: (result: SavedResult) => void
  onClose: () => void
}

type FieldName = 'name' | 'degreeProgrammeId' | 'intakeYear' | 'size'
type Errors = Partial<Record<FieldName | 'form', string>>

/** The backend allows intakes from 2000 to next year (AcademicRules.MaxIntakeYear). */
const maxIntakeYear = new Date().getFullYear() + 1

/** Figma 34 "Manage student batch": name, degree programme, intake year and size. */
export default function BatchDialog({ token, programmes, batch, onDone, onClose }: BatchDialogProps) {
  const [form, setForm] = useState({
    name: batch?.name ?? '',
    degreeProgrammeId: batch?.degreeProgrammeId ?? '',
    intakeYear: batch ? String(batch.intakeYear) : '',
    size: batch ? String(batch.size) : '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  function set(field: FieldName, value: string) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: undefined, form: undefined }))
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const year = Number(form.intakeYear)
    const size = Number(form.size)
    const found: Errors = {}
    if (!form.name.trim()) found.name = 'Enter the batch name, e.g. IT 2026 Batch.'
    if (!form.degreeProgrammeId) found.degreeProgrammeId = 'Choose a degree programme.'
    if (!Number.isInteger(year) || year < 2000 || year > maxIntakeYear) {
      found.intakeYear = `Enter a year from 2000 to ${maxIntakeYear}.`
    }
    if (!Number.isInteger(size) || size < 1 || size > 1000) found.size = 'Enter a whole number from 1 to 1000.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { name: form.name.trim(), degreeProgrammeId: form.degreeProgrammeId, intakeYear: year, size }
    try {
      const saved = batch ? await updateBatch(token, batch.id, request) : await createBatch(token, request)
      onDone({ title: 'Batch saved', message: `${saved.name} is ${batch ? 'updated' : 'added'}.` })
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          intakeYear:
            e.code === 'DUPLICATE'
              ? 'This programme already has a batch for this intake year.'
              : e.fieldError('intakeYear'),
          name: e.fieldError('name'),
          degreeProgrammeId: e.fieldError('degreeProgrammeId'),
          size: e.fieldError('size'),
          form: e.code === 'DUPLICATE' || Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  async function remove() {
    if (!batch) return
    if (!window.confirm(`Delete ${batch.name}?`)) return
    setBusy(true)
    try {
      await deleteBatch(token, batch.id)
      onDone({ title: 'Batch deleted', message: `${batch.name} is deleted.` })
    } catch (e) {
      setBusy(false)
      // 409 IN_USE: the batch still has offerings or students.
      setErrors({ form: (e as Error).message })
    }
  }

  return (
    <Dialog
      title="Manage student batch"
      description={batch ? `Edit ${batch.name}.` : 'Add a student batch.'}
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage student batch">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Batch" error={errors.name}>
          {(input) => (
            <input
              {...input}
              value={form.name}
              placeholder="IT 2026 Batch"
              autoComplete="off"
              onChange={(e) => set('name', e.target.value)}
            />
          )}
        </Field>

        <Field required label="Degree programme" error={errors.degreeProgrammeId}>
          {(input) => (
            <select {...input} value={form.degreeProgrammeId} onChange={(e) => set('degreeProgrammeId', e.target.value)}>
              <option value="">Choose a degree programme</option>
              {programmes.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
          )}
        </Field>

        <div className="coord-form-grid">
          <Field required label="Intake year" error={errors.intakeYear}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={2000}
                max={maxIntakeYear}
                value={form.intakeYear}
                onChange={(e) => set('intakeYear', e.target.value)}
              />
            )}
          </Field>
          <Field required label="Batch size" error={errors.size}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={1}
                max={MAX_COUNT}
                value={form.size}
                onChange={(e) => set('size', e.target.value)}
              />
            )}
          </Field>
        </div>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save batch
          </button>
          {batch && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Delete batch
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
