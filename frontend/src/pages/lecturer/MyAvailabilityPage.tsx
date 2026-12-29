import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { ApiError } from '../../services/apiClient'
import { getMyAvailability, saveMyAvailability } from '../../services/allocationService'
import type { Day, LecturerAvailability } from '../../services/allocationService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import AvailabilityTable from './AvailabilityTable'
import NotLinkedNotice from './NotLinkedNotice'
import { dayEdit, dayNames, halves, replaceDay, teachingDays } from './availabilityText'
import type { DayEdit, Half, HalfMode } from './availabilityText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import { NOTE_MAX_LENGTH } from '../../constants/limits'

type State =
  | { status: 'loading' }
  | { status: 'not-linked' }
  | { status: 'error'; message: string }
  | { status: 'ready'; availability: LecturerAvailability }

/** Screen 20: the lecturer keeps their weekly teaching availability up to date. */
export default function MyAvailabilityPage() {
  const { token } = useAuth()
  const [state, setState] = useState<State>({ status: 'loading' })
  const [editing, setEditing] = useState(false)
  const [message, setMessage] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    getMyAvailability(token)
      .then((availability) => {
        if (!cancelled) setState({ status: 'ready', availability })
      })
      .catch((e: Error) => {
        if (cancelled) return
        if (e instanceof ApiError && (e.code === 'NO_LECTURER_PROFILE' || e.code === 'NOT_A_LECTURER')) {
          setState({ status: 'not-linked' })
        } else {
          setState({ status: 'error', message: e.message })
        }
      })
    return () => {
      cancelled = true
    }
  }, [token])

  return (
    <>
      <PageHeader title="My Availability" subtitle="Maintain your recurring weekly teaching availability" />

      <div className="page-body coord-page">
        {state.status === 'loading' && <p role="status">Loading your availability…</p>}
        {state.status === 'not-linked' && <NotLinkedNotice />}
        {state.status === 'error' && (
          <p role="alert" className="coord-error">
            {state.message}
          </p>
        )}

        {state.status === 'ready' && (
          <>
            <section className="coord-card coord-card-head" aria-label="Weekly availability">
              <h2 className="coord-card-title">Weekly availability · {state.availability.lecturerName}</h2>
              <button
                type="button"
                className="coord-button-primary"
                onClick={() => {
                  setMessage(null)
                  setEditing(true)
                }}
              >
                Edit Availability
              </button>
            </section>

            {message && (
              <p role="status" className="coord-success">
                {message}
              </p>
            )}

            <section className="coord-card" aria-labelledby="recurring-title">
              <h2 id="recurring-title" className="coord-card-title coord-card-head">
                Recurring availability
              </h2>
              <AvailabilityTable windows={state.availability.windows} label="Recurring availability" />
            </section>
          </>
        )}

        <section className="coord-card" aria-labelledby="bookings-title">
          <h2 id="bookings-title" className="coord-card-title">
            Availability and existing bookings
          </h2>
          <p className="coord-muted">
            New or edited sessions are checked against your availability. Review your existing
            teaching commitments before changing your available hours.
          </p>
        </section>
      </div>

      {editing && token && state.status === 'ready' && (
        <EditAvailabilityDialog
          token={token}
          availability={state.availability}
          onSaved={(availability, day) => {
            setEditing(false)
            setState({ status: 'ready', availability })
            setMessage(`Saved your availability for ${dayNames[day]}.`)
          }}
          onClose={() => setEditing(false)}
        />
      )}
    </>
  )
}

interface EditProps {
  token: string
  availability: LecturerAvailability
  onSaved: (availability: LecturerAvailability, day: Day) => void
  onClose: () => void
}

const modeLabels: Record<Half, Record<HalfMode, string>> = {
  morning: { any: 'Available all morning', only: 'Available only between…', off: 'Unavailable' },
  afternoon: { any: 'Available all afternoon', only: 'Available only between…', off: 'Unavailable' },
}

/** Figma 20 "Edit availability": one day at a time; saving sends the whole week. */
function EditAvailabilityDialog({ token, availability, onSaved, onClose }: EditProps) {
  const [edit, setEdit] = useState<DayEdit>(() => dayEdit(availability.windows, 'MONDAY'))
  const [errors, setErrors] = useState<Partial<Record<Half | 'form', string>>>({})
  const [busy, setBusy] = useState(false)

  function setHalf(half: Half, changes: Partial<DayEdit[Half]>) {
    setEdit((e) => ({ ...e, [half]: { ...e[half], ...changes } }))
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Partial<Record<Half | 'form', string>> = {}
    for (const half of ['morning', 'afternoon'] as const) {
      const h = edit[half]
      if (h.mode === 'only' && !(h.start && h.end && h.start < h.end)) {
        found[half] = 'The end time must be after the start time.'
      }
    }
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    try {
      const saved = await saveMyAvailability(token, replaceDay(availability.windows, edit))
      onSaved(saved, edit.day)
    } catch (e) {
      setBusy(false)
      const fieldMessages =
        e instanceof ApiError ? Object.values(e.fieldErrors).flat().filter(Boolean) : []
      setErrors({ form: fieldMessages[0] ?? (e as Error).message })
    }
  }

  return (
    <Dialog
      title="Edit availability"
      description="Choose a day, then when you can teach in the morning and the afternoon."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Edit availability">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Day">
          {(input) => (
            <select
              {...input}
              value={edit.day}
              onChange={(e) => {
                setErrors({})
                setEdit(dayEdit(availability.windows, e.target.value as Day))
              }}
            >
              {teachingDays.map((d) => (
                <option key={d} value={d}>
                  {dayNames[d]}
                </option>
              ))}
            </select>
          )}
        </Field>

        {(['morning', 'afternoon'] as const).map((half) => (
          <div key={half} className="coord-dialog-body">
            <Field required
              label={`${halves[half].label} (${halves[half].start}–${halves[half].end})`}
              error={errors[half]}
            >
              {(input) => (
                <select
                  {...input}
                  value={edit[half].mode}
                  onChange={(e) => {
                    const mode = e.target.value as HalfMode
                    setHalf(half, mode === 'only' ? { mode } : { mode, ...halves[half] })
                  }}
                >
                  {(Object.keys(modeLabels[half]) as HalfMode[]).map((m) => (
                    <option key={m} value={m}>
                      {modeLabels[half][m]}
                    </option>
                  ))}
                </select>
              )}
            </Field>
            {edit[half].mode === 'only' && (
              <div className="coord-form-grid">
                <Field required label={`${halves[half].label} from`}>
                  {(input) => (
                    <input
                      {...input}
                      type="time"
                      step={900}
                      min={halves[half].start}
                      max={halves[half].end}
                      value={edit[half].start}
                      onChange={(e) => setHalf(half, { start: e.target.value })}
                    />
                  )}
                </Field>
                <Field required label={`${halves[half].label} until`}>
                  {(input) => (
                    <input
                      {...input}
                      type="time"
                      step={900}
                      min={halves[half].start}
                      max={halves[half].end}
                      value={edit[half].end}
                      onChange={(e) => setHalf(half, { end: e.target.value })}
                    />
                  )}
                </Field>
              </div>
            )}
          </div>
        ))}

        <Field label="Reason for change">
          {(input) => (
            <input
              {...input}
              maxLength={NOTE_MAX_LENGTH}
              placeholder="Department meeting"
              value={edit.reason}
              onChange={(e) => setEdit((d) => ({ ...d, reason: e.target.value }))}
            />
          )}
        </Field>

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
