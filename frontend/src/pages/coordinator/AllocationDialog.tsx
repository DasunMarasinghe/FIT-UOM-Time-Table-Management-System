import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../services/apiClient'
import {
  createAllocation,
  deleteAllocation,
  listLecturerSuggestions,
  updateAllocation,
} from '../../services/allocationService'
import type { Allocation, AllocationRole, LecturerSuggestion } from '../../services/allocationService'
import type { Offering } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { MAX_WEEKLY_HOURS } from '../../constants/limits'

interface AllocationDialogProps {
  token: string
  semesterId: string
  /** The semester's subjects (offerings). */
  offerings: Offering[]
  /** Set when editing an allocation. */
  allocation?: Allocation
  /** Set when "Assign" was chosen for one subject. */
  offeringId?: string
  onDone: (message: string) => void
  onClose: () => void
}

/** Suggestions loaded for one subject, so a stale answer is ignored. */
interface Loaded {
  offeringId: string
  suggestions: LecturerSuggestion[] | null
  error: string | null
}

type Errors = Partial<Record<'offering' | 'lecturer' | 'weeklyHours' | 'form', string>>

/** Figma 04 "Allocate Lecturer": a subject, a lecturer (best suggestion first) and the weekly load. */
export default function AllocationDialog({
  token,
  semesterId,
  offerings,
  allocation,
  offeringId: presetOffering,
  onDone,
  onClose,
}: AllocationDialogProps) {
  const editing = Boolean(allocation)
  const [offeringId, setOfferingId] = useState(allocation?.offeringId ?? presetOffering ?? '')
  const [lecturerId, setLecturerId] = useState(allocation?.lecturerId ?? '')
  const [weeklyHours, setWeeklyHours] = useState(String(allocation?.weeklyHours ?? 2))
  const [role, setRole] = useState<AllocationRole>(allocation?.role ?? 'MAIN')
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  const offering = offerings.find((o) => o.id === offeringId)

  useEffect(() => {
    if (!offeringId) return
    let cancelled = false
    listLecturerSuggestions(token, offeringId)
      .then((suggestions) => {
        if (cancelled) return
        setLoaded({ offeringId, suggestions, error: null })
        // A new allocation starts with the best suggestion.
        if (!editing) setLecturerId((current) => current || suggestions[0]?.lecturerId || '')
      })
      .catch((e: Error) => {
        if (!cancelled) setLoaded({ offeringId, suggestions: null, error: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token, offeringId, editing])

  const current = loaded?.offeringId === offeringId ? loaded : null
  const suggestions = current?.suggestions ?? []
  const chosen = suggestions.find((s) => s.lecturerId === lecturerId)

  function chooseSubject(id: string) {
    setOfferingId(id)
    setLecturerId('')
    setErrors({})
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const hours = Number(weeklyHours)
    const found: Errors = {}
    if (!offeringId) found.offering = 'Choose a subject.'
    if (!lecturerId) found.lecturer = 'Choose a lecturer.'
    if (!Number.isInteger(hours) || hours < 1 || hours > 40) {
      found.weeklyHours = 'Enter whole hours from 1 to 40.'
    }
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { offeringId, lecturerId, weeklyHours: hours, role }
    try {
      const saved = allocation
        ? await updateAllocation(token, allocation.id, request)
        : await createAllocation(token, request)
      onDone(
        `${allocation ? 'Updated' : 'Allocated'} ${saved.lecturerName} to ${saved.subjectCode} ` +
          `(${saved.batchName}), ${saved.weeklyHours} hours a week.`,
      )
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          offering: e.fieldError('offeringId'),
          lecturer: e.fieldError('lecturerId'),
          weeklyHours: e.fieldError('weeklyHours'),
          form:
            e.code === 'DUPLICATE'
              ? 'This lecturer is already allocated to this subject.'
              : Object.keys(e.fieldErrors).length > 0
                ? undefined
                : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  async function remove() {
    if (!allocation) return
    const label = `${allocation.lecturerName} from ${allocation.subjectCode}`
    if (!window.confirm(`Remove ${label}? Their timetable sessions for it stay, but show as a problem.`)) {
      return
    }
    setBusy(true)
    try {
      await deleteAllocation(token, allocation.id)
      onDone(`Removed ${label}.`)
    } catch (e) {
      setBusy(false)
      setErrors({ form: (e as Error).message })
    }
  }

  const sortedOfferings = [...offerings].sort(
    (a, b) => a.subjectCode.localeCompare(b.subjectCode) || a.batchName.localeCompare(b.batchName),
  )

  return (
    <Dialog
      title={editing ? 'Edit allocation' : 'Allocate Lecturer'}
      description="Assign a lecturer to a subject and batch after reviewing availability and workload."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label={editing ? 'Edit allocation' : 'Allocate lecturer'}>
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Subject" error={errors.offering}>
          {(input) => (
            <select
              {...input}
              value={offeringId}
              disabled={editing}
              onChange={(e) => chooseSubject(e.target.value)}
            >
              <option value="">Choose a subject</option>
              {sortedOfferings.map((o) => (
                <option key={o.id} value={o.id}>
                  {o.subjectCode} · {o.subjectName} · {o.batchName}
                </option>
              ))}
            </select>
          )}
        </Field>

        <Field required label="Batch">
          {(input) => (
            <input
              {...input}
              readOnly
              value={offering ? `${offering.batchName} · ${offering.expectedStudents} students` : ''}
            />
          )}
        </Field>

        <Field required label="Lecturer" error={errors.lecturer}>
          {(input) => (
            <select
              {...input}
              value={lecturerId}
              disabled={!offeringId}
              onChange={(e) => setLecturerId(e.target.value)}
            >
              {!offeringId && <option value="">Choose a subject first</option>}
              {offeringId && !current && <option value="">Loading lecturers…</option>}
              {offeringId && current && !allocation && suggestions.length === 0 && (
                <option value="">No other lecturer is free to take it</option>
              )}
              {allocation && (
                <option value={allocation.lecturerId}>{allocation.lecturerName} (current)</option>
              )}
              {suggestions.map((s) => (
                <option key={s.lecturerId} value={s.lecturerId}>
                  {s.lecturerName} · Current load: {s.currentWeeklyHours} hours/week
                  {s.overLimit ? ' · over limit' : ''}
                </option>
              ))}
            </select>
          )}
        </Field>
        {current?.error && <p className="coord-error">{current.error}</p>}
        {chosen && (
          <p className={chosen.warning ? 'coord-warning-box' : 'coord-muted'}>
            Score {chosen.score}/100 · {chosen.freeWeeklyHours} of {chosen.maxWeeklyHours} hours free.{' '}
            {chosen.warning ?? chosen.reason}
          </p>
        )}

        <div className="coord-form-grid">
          <Field required label="Weekly load (hours)" error={errors.weeklyHours}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={1}
                max={MAX_WEEKLY_HOURS}
                value={weeklyHours}
                onChange={(e) => setWeeklyHours(e.target.value)}
              />
            )}
          </Field>
          <Field required label="Role">
            {(input) => (
              <select {...input} value={role} onChange={(e) => setRole(e.target.value as AllocationRole)}>
                <option value="MAIN">Main lecturer</option>
                <option value="ASSISTANT">Assistant</option>
              </select>
            )}
          </Field>
        </div>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save allocation
          </button>
          <Link
            className="coord-button coord-dialog-link"
            to={`/coordinator/workload?semesterId=${encodeURIComponent(semesterId)}`}
          >
            Inspect lecturer workload
          </Link>
          {allocation && (
            <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
              Remove allocation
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
