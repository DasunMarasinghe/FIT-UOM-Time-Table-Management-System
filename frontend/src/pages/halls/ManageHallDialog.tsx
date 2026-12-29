import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../services/apiClient'
import type { HallState } from '../../services/hallDashboardService'
import {
  addHallEquipment,
  createHall,
  listEquipmentTypes,
  listHallEquipment,
  removeHallEquipment,
  updateHall,
} from '../../services/hallsService'
import type { Building, EquipmentType, HallEquipment, HallType } from '../../services/hallsService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import './HallsPages.css'
import { MAX_COUNT } from '../../constants/limits'

interface ManageHallDialogProps {
  token: string
  buildings: Building[]
  /** Set when editing a hall; empty for "+ Add Hall". */
  hall?: HallState
  onDone: (message: string) => void
  onClose: () => void
}

/** The equipment types, and the hall's current records (none for a new hall). */
interface Loaded {
  types: EquipmentType[]
  records: HallEquipment[]
}

type Errors = Partial<Record<'name' | 'building' | 'capacity' | 'form', string>>

/** Figma 15 "Manage hall": name, building, capacity, hall type and the equipment it has. */
export default function ManageHallDialog({ token, buildings, hall, onDone, onClose }: ManageHallDialogProps) {
  const editing = Boolean(hall)
  const [name, setName] = useState(hall?.name ?? '')
  const [buildingId, setBuildingId] = useState(hall?.buildingId ?? '')
  const [capacity, setCapacity] = useState(String(hall?.capacity ?? ''))
  const [hallType, setHallType] = useState<HallType>(hall?.hallType ?? 'LECTURE_HALL')
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  /** Equipment type ids ticked. Null until the hall's own equipment has loaded. */
  const [equipment, setEquipment] = useState<Set<string> | null>(null)
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let cancelled = false
    Promise.all([listEquipmentTypes(token), hall ? listHallEquipment(token, hall.hallId) : Promise.resolve([])])
      .then(([types, records]) => {
        if (cancelled) return
        setLoaded({ types, records })
        setEquipment(new Set(records.map((r) => r.equipmentId)))
      })
      .catch((e: Error) => {
        if (!cancelled) setLoadError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, hall])

  function toggle(typeId: string, on: boolean) {
    setEquipment((current) => {
      const next = new Set(current)
      if (on) next.add(typeId)
      else next.delete(typeId)
      return next
    })
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const seats = Number(capacity)
    const found: Errors = {}
    if (!name.trim()) found.name = 'Enter the hall name.'
    else if (name.trim().length > 100) found.name = 'The name can have at most 100 characters.'
    if (!buildingId) found.building = 'Choose a building.'
    if (!Number.isInteger(seats) || seats < 1 || seats > 1000) {
      found.capacity = 'Enter whole seats from 1 to 1000.'
    }
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { name: name.trim(), buildingId, capacity: seats, hallType }
    let savedId: string
    let savedName: string
    try {
      const saved = hall ? await updateHall(token, hall.hallId, request) : await createHall(token, request)
      savedId = saved.id
      savedName = saved.name
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          name: e.fieldError('name'),
          building: e.fieldError('buildingId'),
          capacity: e.fieldError('capacity'),
          form:
            e.code === 'DUPLICATE'
              ? 'A hall with this name already exists.'
              : Object.keys(e.fieldErrors).length > 0
                ? undefined
                : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
      return
    }

    // The hall is saved; now bring its equipment in line with the ticks.
    try {
      const had = loaded?.records ?? []
      const ticked = equipment ?? new Set<string>()
      for (const typeId of ticked) {
        if (!had.some((r) => r.equipmentId === typeId)) await addHallEquipment(token, savedId, typeId)
      }
      for (const record of had) {
        if (!ticked.has(record.equipmentId)) await removeHallEquipment(token, savedId, record.id)
      }
    } catch (e) {
      setBusy(false)
      setErrors({ form: `${savedName} was saved, but its equipment could not be updated: ${(e as Error).message}` })
      return
    }

    onDone(`${editing ? 'Updated' : 'Added'} ${savedName}.`)
  }

  return (
    <Dialog
      title="Manage hall"
      description="Set the hall's building, size, type and the equipment it has."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage hall">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Hall" error={errors.name}>
          {(input) => <input {...input} value={name} onChange={(e) => setName(e.target.value)} />}
        </Field>

        <Field required label="Building" error={errors.building}>
          {(input) => (
            <select {...input} value={buildingId} onChange={(e) => setBuildingId(e.target.value)}>
              <option value="">Choose a building</option>
              {buildings.map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </select>
          )}
        </Field>
        {buildings.length === 0 && (
          <p className="coord-warning-box">
            You do not manage any building yet. Ask an administrator to make you the manager of one.
          </p>
        )}

        <div className="coord-form-grid">
          <Field required label="Capacity" error={errors.capacity}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={1}
                max={MAX_COUNT}
                value={capacity}
                onChange={(e) => setCapacity(e.target.value)}
              />
            )}
          </Field>
          <Field required label="Hall type">
            {(input) => (
              <select {...input} value={hallType} onChange={(e) => setHallType(e.target.value as HallType)}>
                <option value="LECTURE_HALL">Lecture hall</option>
                <option value="COMPUTER_LAB">Computer lab</option>
              </select>
            )}
          </Field>
        </div>

        <fieldset className="halls-equipment">
          <legend>Equipment</legend>
          {loadError && <p className="coord-error">{loadError}</p>}
          {!loaded && !loadError && <p className="coord-muted">Loading equipment…</p>}
          {loaded && loaded.types.length === 0 && (
            <p className="coord-muted">No equipment types have been added yet.</p>
          )}
          {loaded && equipment && (
            <div className="halls-equipment-options">
              {loaded.types.map((type) => (
                <label key={type.id}>
                  <input
                    type="checkbox"
                    checked={equipment.has(type.id)}
                    onChange={(e) => toggle(type.id, e.target.checked)}
                  />
                  {type.name}
                </label>
              ))}
            </div>
          )}
        </fieldset>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save hall
          </button>
          {hall && (
            <Link className="coord-button coord-dialog-link" to={`/halls/${hall.hallId}`}>
              Equipment and availability
            </Link>
          )}
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
