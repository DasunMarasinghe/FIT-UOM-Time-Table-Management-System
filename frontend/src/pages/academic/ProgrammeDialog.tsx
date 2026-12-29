import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { createProgramme, deleteProgramme, updateProgramme } from '../../services/academicService'
import type { Department, Programme, ProgrammeStatus } from '../../services/academicService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import type { SavedResult } from './SavedDialog'

interface ProgrammeDialogProps {
  token: string
  departments: Department[]
  /** Set when editing; a new programme otherwise. */
  programme?: Programme
  onDone: (result: SavedResult) => void
  onClose: () => void
}

type FieldName = 'code' | 'name' | 'departmentId'
type Errors = Partial<Record<FieldName | 'form', string>>

/** Same rule as the backend (DegreeProgrammeRequestValidator). */
const codePattern = /^[A-Z0-9-]{2,20}$/

/** Figma 35 "Manage degree programme": code, name, department and status. */
export default function ProgrammeDialog({ token, departments, programme, onDone, onClose }: ProgrammeDialogProps) {
  const [form, setForm] = useState({
    code: programme?.code ?? '',
    name: programme?.name ?? '',
    departmentId: programme?.departmentId ?? '',
    status: programme?.status ?? ('ACTIVE' as ProgrammeStatus),
  })
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  function set<K extends keyof typeof form>(field: K, value: (typeof form)[K]) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: undefined, form: undefined }))
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Errors = {}
    if (!codePattern.test(form.code.trim())) {
      found.code = 'Use 2 to 20 capital letters, digits or dashes, e.g. IT.'
    }
    if (!form.name.trim()) found.name = 'Enter the programme name.'
    if (!form.departmentId) found.departmentId = 'Choose a department.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { ...form, code: form.code.trim(), name: form.name.trim() }
    try {
      const saved = programme
        ? await updateProgramme(token, programme.id, request)
        : await createProgramme(token, request)
      onDone({
        title: 'Programme saved',
        message: `${saved.code} ${saved.name} is ${programme ? 'updated' : 'added'}.`,
      })
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          code: e.code === 'DUPLICATE' ? `Programme code ${request.code} is already used.` : e.fieldError('code'),
          name: e.fieldError('name'),
          departmentId: e.fieldError('departmentId'),
          form: e.code === 'DUPLICATE' || Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  async function remove() {
    if (!programme) return
    if (!window.confirm(`Delete ${programme.code} ${programme.name}?`)) return
    setBusy(true)
    try {
      await deleteProgramme(token, programme.id)
      onDone({ title: 'Programme deleted', message: `${programme.code} ${programme.name} is deleted.` })
    } catch (e) {
      setBusy(false)
      // 409 IN_USE: the programme still has batches.
      setErrors({ form: (e as Error).message })
    }
  }

  return (
    <Dialog
      title="Manage degree programme"
      description={programme ? `Edit ${programme.code}.` : 'Add a degree programme.'}
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage degree programme">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Programme code" error={errors.code}>
          {(input) => (
            <input
              {...input}
              value={form.code}
              placeholder="IT"
              autoComplete="off"
              onChange={(e) => set('code', e.target.value.toUpperCase())}
            />
          )}
        </Field>

        <Field required label="Programme name" error={errors.name}>
          {(input) => (
            <input {...input} value={form.name} autoComplete="off" onChange={(e) => set('name', e.target.value)} />
          )}
        </Field>

        <Field required label="Department" error={errors.departmentId}>
          {(input) => (
            <select {...input} value={form.departmentId} onChange={(e) => set('departmentId', e.target.value)}>
              <option value="">Choose a department</option>
              {departments.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name}
                </option>
              ))}
            </select>
          )}
        </Field>

        <Field required label="Status">
          {(input) => (
            <select
              {...input}
              value={form.status}
              onChange={(e) => set('status', e.target.value as ProgrammeStatus)}
            >
              <option value="ACTIVE">Active</option>
              <option value="INACTIVE">Inactive</option>
            </select>
          )}
        </Field>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save programme
          </button>
          {programme && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Delete programme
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
