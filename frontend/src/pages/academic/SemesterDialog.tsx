import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { createSemester, deleteSemester, semesterName, updateSemester } from '../../services/academicService'
import type { Semester, SemesterStatus, WeekPattern } from '../../services/academicService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import type { SavedResult } from './SavedDialog'
import { statusLabels, weekPatternLabels } from './academicText'

interface SemesterDialogProps {
  token: string
  /** Set when editing; a new semester otherwise. */
  semester?: Semester
  onDone: (result: SavedResult) => void
  onClose: () => void
}

type FieldName = 'academicYear' | 'number' | 'startDate' | 'endDate'
type Errors = Partial<Record<FieldName | 'form', string>>

/** Status only moves forward; a new semester cannot start closed. */
const allowedStatuses: Record<SemesterStatus | 'NEW', SemesterStatus[]> = {
  NEW: ['DRAFT', 'ACTIVE'],
  DRAFT: ['DRAFT', 'ACTIVE', 'CLOSED'],
  ACTIVE: ['ACTIVE', 'CLOSED'],
  CLOSED: ['CLOSED'],
}

/** "2026/2027": the next academic year after today's. */
function defaultAcademicYear() {
  const year = new Date().getFullYear()
  return `${year}/${year + 1}`
}

/**
 * Figma 16 "Manage semester": academic year, semester number, start and end dates and the week
 * pattern, plus the status (Draft, Active, Closed). A closed semester is read-only.
 */
export default function SemesterDialog({ token, semester, onDone, onClose }: SemesterDialogProps) {
  const [form, setForm] = useState({
    academicYear: semester?.academicYear ?? defaultAcademicYear(),
    number: String(semester?.number ?? 1),
    startDate: semester?.startDate ?? '',
    endDate: semester?.endDate ?? '',
    weekPattern: semester?.weekPattern ?? ('WEEKLY' as WeekPattern),
    status: semester?.status ?? ('DRAFT' as SemesterStatus),
  })
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)
  const closed = semester?.status === 'CLOSED'

  function set<K extends keyof typeof form>(field: K, value: (typeof form)[K]) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: undefined, form: undefined }))
  }

  function check(): Errors {
    const found: Errors = {}
    const match = /^(\d{4})\/(\d{4})$/.exec(form.academicYear.trim())
    if (!match || Number(match[2]) !== Number(match[1]) + 1) {
      found.academicYear = 'Use two consecutive years, e.g. 2026/2027.'
    }
    if (!form.startDate) found.startDate = 'Choose the start date.'
    if (!form.endDate) found.endDate = 'Choose the end date.'
    else if (form.startDate && form.endDate <= form.startDate) found.endDate = 'End date must be after the start date.'
    return found
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const found = check()
    setErrors(found)
    if (Object.keys(found).length > 0) return

    if (
      semester &&
      form.status !== semester.status &&
      !window.confirm(
        form.status === 'ACTIVE'
          ? 'Make this the active semester? Students and lecturers will see its timetable.'
          : 'Close this semester? It cannot be changed afterwards.',
      )
    ) {
      return
    }

    setBusy(true)
    const request = { ...form, academicYear: form.academicYear.trim(), number: Number(form.number) }
    try {
      const saved = semester
        ? await updateSemester(token, semester.id, request)
        : await createSemester(token, request)
      onDone({
        title: 'Semester saved',
        message:
          saved.status === 'DRAFT'
            ? `${semesterName(saved)} is saved. It stays a draft until it is made active.`
            : `${semesterName(saved)} is saved as ${statusLabels[saved.status].toLowerCase()}.`,
      })
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          academicYear:
            e.code === 'DUPLICATE'
              ? `${request.academicYear} already has a Semester ${request.number}.`
              : e.fieldError('academicYear'),
          number: e.fieldError('number'),
          startDate: e.fieldError('startDate'),
          endDate: e.fieldError('endDate'),
          // 409s (another semester active, has classes, unresolved clashes...) explain themselves.
          form: e.code === 'DUPLICATE' || Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  async function remove() {
    if (!semester) return
    const name = semesterName(semester)
    if (!window.confirm(`Delete ${name} and its non-teaching dates?`)) return
    setBusy(true)
    try {
      await deleteSemester(token, semester.id)
      onDone({ title: 'Semester deleted', message: `${name} is deleted.` })
    } catch (e) {
      setBusy(false)
      // 409 IN_USE: the semester still has offerings.
      setErrors({ form: (e as Error).message })
    }
  }

  return (
    <Dialog
      title="Manage semester"
      description={
        closed
          ? 'This semester is closed, so it can no longer be changed.'
          : semester
            ? `Edit ${semesterName(semester)}.`
            : 'Add a semester. It starts as a draft.'
      }
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage semester">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <fieldset className="acad-fieldset" disabled={closed}>
          <div className="coord-form-grid">
            <Field required label="Academic year" error={errors.academicYear}>
              {(input) => (
                <input
                  {...input}
                  value={form.academicYear}
                  placeholder="2026/2027"
                  autoComplete="off"
                  onChange={(e) => set('academicYear', e.target.value)}
                />
              )}
            </Field>
            <Field required label="Semester" error={errors.number}>
              {(input) => (
                <select {...input} value={form.number} onChange={(e) => set('number', e.target.value)}>
                  {[1, 2, 3].map((n) => (
                    <option key={n} value={n}>
                      Semester {n}
                    </option>
                  ))}
                </select>
              )}
            </Field>
          </div>

          <div className="coord-form-grid">
            <Field required label="Start date" error={errors.startDate}>
              {(input) => (
                <input
                  {...input}
                  type="date"
                  value={form.startDate}
                  onChange={(e) => set('startDate', e.target.value)}
                />
              )}
            </Field>
            <Field required label="End date" error={errors.endDate}>
              {(input) => (
                <input
                  {...input}
                  type="date"
                  value={form.endDate}
                  min={form.startDate || undefined}
                  onChange={(e) => set('endDate', e.target.value)}
                />
              )}
            </Field>
          </div>

          <div className="coord-form-grid">
            <Field required label="Week pattern">
              {(input) => (
                <select
                  {...input}
                  value={form.weekPattern}
                  onChange={(e) => set('weekPattern', e.target.value as WeekPattern)}
                >
                  {(Object.keys(weekPatternLabels) as WeekPattern[]).map((p) => (
                    <option key={p} value={p}>
                      {weekPatternLabels[p]}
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
                  onChange={(e) => set('status', e.target.value as SemesterStatus)}
                >
                  {allowedStatuses[semester?.status ?? 'NEW'].map((s) => (
                    <option key={s} value={s}>
                      {statusLabels[s]}
                    </option>
                  ))}
                </select>
              )}
            </Field>
          </div>
        </fieldset>

        <div className="coord-dialog-buttons">
          {!closed && (
            <button type="submit" className="coord-button-primary" disabled={busy}>
              Save semester
            </button>
          )}
          {semester && !closed && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Delete semester
            </button>
          )}
          <button type="button" className="coord-button" onClick={onClose}>
            {closed ? 'Close' : 'Cancel'}
          </button>
        </div>
      </form>
    </Dialog>
  )
}
