import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { createSubject, deleteSubject, updateSubject } from '../../services/academicService'
import type { Department, Subject } from '../../services/academicService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import type { SavedResult } from './SavedDialog'
import { MAX_WEEKLY_HOURS } from '../../constants/limits'

interface SubjectDialogProps {
  token: string
  departments: Department[]
  /** Set when editing; a new subject otherwise. */
  subject?: Subject
  /** Called after a save or delete, with the message for the confirmation. */
  onDone: (result: SavedResult) => void
  onClose: () => void
}

type FieldName = 'code' | 'name' | 'departmentId' | 'credits' | 'weeklyHours'
type Errors = Partial<Record<FieldName | 'form', string>>

/** Same rule as the backend (AcademicRules.SubjectCodePattern). */
const codePattern = /^[A-Z]{2}\d{4}$/

/** Figma 13 "Manage subject": code, name, department, plus the credits and weekly hours the API needs. */
export default function SubjectDialog({ token, departments, subject, onDone, onClose }: SubjectDialogProps) {
  const [form, setForm] = useState({
    code: subject?.code ?? '',
    name: subject?.name ?? '',
    departmentId: subject?.departmentId ?? '',
    credits: subject ? String(subject.credits) : '',
    weeklyHours: subject ? String(subject.weeklyHours) : '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  function set(field: FieldName, value: string) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: undefined, form: undefined }))
  }

  function check(): Errors {
    const found: Errors = {}
    const credits = Number(form.credits)
    const hours = Number(form.weeklyHours)
    if (!codePattern.test(form.code.trim())) {
      found.code = 'Use two capital letters and four digits, e.g. IN2101.'
    }
    if (!form.name.trim()) found.name = 'Enter the subject name.'
    if (!form.departmentId) found.departmentId = 'Choose a department.'
    if (!form.credits || !(credits > 0 && credits <= 20)) found.credits = 'Enter credits from 0.5 to 20.'
    if (!Number.isInteger(hours) || hours < 1 || hours > 40) {
      found.weeklyHours = 'Enter whole hours from 1 to 40.'
    }
    return found
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const found = check()
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = {
      code: form.code.trim(),
      name: form.name.trim(),
      departmentId: form.departmentId,
      credits: Number(form.credits),
      weeklyHours: Number(form.weeklyHours),
    }
    try {
      const saved = subject
        ? await updateSubject(token, subject.id, request)
        : await createSubject(token, request)
      onDone({
        title: 'Subject saved',
        message: `${saved.code} ${saved.name} is ${subject ? 'updated' : 'added'}.`,
      })
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          code: e.code === 'DUPLICATE' ? `Subject code ${request.code} is already used.` : e.fieldError('code'),
          name: e.fieldError('name'),
          departmentId: e.fieldError('departmentId'),
          credits: e.fieldError('credits'),
          weeklyHours: e.fieldError('weeklyHours'),
          form: e.code === 'DUPLICATE' || Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  async function remove() {
    if (!subject) return
    if (!window.confirm(`Delete ${subject.code} ${subject.name}?`)) return
    setBusy(true)
    try {
      await deleteSubject(token, subject.id)
      onDone({ title: 'Subject deleted', message: `${subject.code} ${subject.name} is deleted.` })
    } catch (e) {
      setBusy(false)
      // 409 IN_USE explains what still uses it, e.g. "IN2101 has 2 offerings".
      setErrors({ form: (e as Error).message })
    }
  }

  return (
    <Dialog
      title="Manage subject"
      description={subject ? `Edit ${subject.code}.` : 'Add a subject to the catalogue.'}
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage subject">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Subject code" error={errors.code}>
          {(input) => (
            <input
              {...input}
              value={form.code}
              placeholder="IN2101"
              autoComplete="off"
              onChange={(e) => set('code', e.target.value.toUpperCase())}
            />
          )}
        </Field>

        <Field required label="Subject name" error={errors.name}>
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

        <div className="coord-form-grid">
          <Field required label="Credits" error={errors.credits}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={0.5}
                max={20}
                step={0.5}
                value={form.credits}
                onChange={(e) => set('credits', e.target.value)}
              />
            )}
          </Field>
          <Field required label="Weekly hours" error={errors.weeklyHours}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={1}
                max={MAX_WEEKLY_HOURS}
                value={form.weeklyHours}
                onChange={(e) => set('weeklyHours', e.target.value)}
              />
            )}
          </Field>
        </div>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save subject
          </button>
          {subject && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Delete subject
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
