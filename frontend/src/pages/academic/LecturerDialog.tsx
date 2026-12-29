import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { createLecturer, deleteLecturer, lecturerDisplayName, updateLecturer } from '../../services/academicService'
import type { Department, Lecturer } from '../../services/academicService'
import { getLecturerAvailability } from '../../services/allocationService'
import type { AvailabilityWindow } from '../../services/allocationService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import type { SavedResult } from './SavedDialog'
import { MAX_WEEKLY_HOURS } from '../../constants/limits'

interface LecturerDialogProps {
  token: string
  departments: Department[]
  /** Set for "View profile"; a new lecturer otherwise. */
  lecturer?: Lecturer
  onDone: (result: SavedResult) => void
  onClose: () => void
}

type FieldName = 'fullName' | 'email' | 'departmentId' | 'title' | 'maxWeeklyHours'
type Errors = Partial<Record<FieldName | 'form', string>>

const titles = ['Prof.', 'Dr.', 'Mr.', 'Ms.', 'Mrs.']

const dayName = (day: string) => day.charAt(0) + day.slice(1).toLowerCase()
const time = (t: string) => t.slice(0, 5)

/**
 * Figma 14 "Manage lecturer profile": name, email and department, plus the title and the
 * maximum weekly hours the workload checks use.
 */
export default function LecturerDialog({ token, departments, lecturer, onDone, onClose }: LecturerDialogProps) {
  const [form, setForm] = useState({
    fullName: lecturer?.fullName ?? '',
    email: lecturer?.email ?? '',
    departmentId: lecturer?.departmentId ?? '',
    title: lecturer?.title ?? 'Dr.',
    maxWeeklyHours: lecturer ? String(lecturer.maxWeeklyHours) : '20',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)
  const [windows, setWindows] = useState<AvailabilityWindow[] | null>(null)

  useEffect(() => {
    if (!lecturer) return
    let cancelled = false
    getLecturerAvailability(token, lecturer.id)
      .then((found) => {
        if (!cancelled) setWindows(found.windows)
      })
      .catch(() => {
        if (!cancelled) setWindows([])
      })
    return () => {
      cancelled = true
    }
  }, [token, lecturer])

  function set(field: FieldName, value: string) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: undefined, form: undefined }))
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const hours = Number(form.maxWeeklyHours)
    const email = form.email.trim()
    const found: Errors = {}
    if (!form.fullName.trim()) found.fullName = 'Enter the name.'
    if (email && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) found.email = 'Enter a valid email address.'
    if (!form.departmentId) found.departmentId = 'Choose a department.'
    if (!form.title.trim()) found.title = 'Choose a title.'
    if (!Number.isInteger(hours) || hours < 1 || hours > 40) found.maxWeeklyHours = 'Enter whole hours from 1 to 40.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = {
      fullName: form.fullName.trim(),
      email: email || null,
      // Keep the linked sign-in account; Users & Access links new ones.
      userId: lecturer?.userId ?? null,
      departmentId: form.departmentId,
      title: form.title.trim(),
      maxWeeklyHours: hours,
    }
    try {
      const saved = lecturer
        ? await updateLecturer(token, lecturer.id, request)
        : await createLecturer(token, request)
      onDone({
        title: 'Lecturer saved',
        message: `${lecturerDisplayName(saved)}'s profile is ${lecturer ? 'updated' : 'added'}.`,
      })
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          fullName: e.fieldError('fullName'),
          email: e.code === 'DUPLICATE' ? 'This email is already used by another lecturer.' : e.fieldError('email'),
          departmentId: e.fieldError('departmentId'),
          title: e.fieldError('title'),
          maxWeeklyHours: e.fieldError('maxWeeklyHours'),
          form: e.code === 'DUPLICATE' || Object.keys(e.fieldErrors).length > 0 ? undefined : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  async function remove() {
    if (!lecturer) return
    const name = lecturerDisplayName(lecturer)
    if (!window.confirm(`Delete ${name}?`)) return
    setBusy(true)
    try {
      await deleteLecturer(token, lecturer.id)
      onDone({ title: 'Lecturer deleted', message: `${name} is deleted.` })
    } catch (e) {
      setBusy(false)
      // 409 IN_USE: the lecturer still has allocations, classes or availability.
      setErrors({ form: (e as Error).message })
    }
  }

  const unavailable = windows?.filter((w) => !w.available) ?? []

  return (
    <Dialog
      title="Manage lecturer profile"
      description={lecturer ? `View and edit ${lecturerDisplayName(lecturer)}.` : 'Add a lecturer.'}
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage lecturer profile">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <div className="acad-form-name">
          <Field required label="Title" error={errors.title}>
            {(input) => (
              <select {...input} value={form.title} onChange={(e) => set('title', e.target.value)}>
                {!titles.includes(form.title) && <option value={form.title}>{form.title}</option>}
                {titles.map((t) => (
                  <option key={t} value={t}>
                    {t}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field required label="Name" error={errors.fullName}>
            {(input) => (
              <input
                {...input}
                value={form.fullName}
                autoComplete="off"
                onChange={(e) => set('fullName', e.target.value)}
              />
            )}
          </Field>
        </div>

        <Field label="Email" error={errors.email}>
          {(input) => (
            <input
              {...input}
              type="email"
              value={form.email}
              autoComplete="off"
              onChange={(e) => set('email', e.target.value)}
            />
          )}
        </Field>

        <div className="coord-form-grid">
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
          <Field required label="Max weekly hours" error={errors.maxWeeklyHours}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={1}
                max={MAX_WEEKLY_HOURS}
                value={form.maxWeeklyHours}
                onChange={(e) => set('maxWeeklyHours', e.target.value)}
              />
            )}
          </Field>
        </div>

        {lecturer && (
          <section aria-label="Weekly availability" className="acad-availability">
            <h3 className="acad-availability-title">Weekly availability</h3>
            {windows === null && <p className="coord-muted">Loading availability…</p>}
            {windows?.length === 0 && <p className="coord-muted">No limits set: available at all teaching times.</p>}
            {windows && windows.length > 0 && unavailable.length === 0 && (
              <p className="coord-muted">Teaches only in the times set on My Availability.</p>
            )}
            {unavailable.length > 0 && (
              <ul className="acad-availability-list">
                {unavailable.map((w) => (
                  <li key={`${w.dayOfWeek}-${w.startTime}`}>
                    Not available {dayName(w.dayOfWeek)} {time(w.startTime)}–{time(w.endTime)}
                    {w.reason ? ` · ${w.reason}` : ''}
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save lecturer
          </button>
          {lecturer && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Delete lecturer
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
