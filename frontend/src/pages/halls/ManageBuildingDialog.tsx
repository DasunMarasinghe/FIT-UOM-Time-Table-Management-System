import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { createBuilding, updateBuilding } from '../../services/hallsService'
import type { Building } from '../../services/hallsService'
import { listUsers } from '../../services/usersService'
import type { UserListItem } from '../../services/usersService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'

interface ManageBuildingDialogProps {
  token: string
  /** Set when editing a building; empty for "+ Add building". */
  building?: Building
  onDone: (message: string) => void
  onClose: () => void
}

type Errors = Partial<Record<'name' | 'location' | 'manager' | 'form', string>>

/**
 * A building and the hall manager who looks after it. Only that manager (and administrators)
 * can change the halls in it, so this is where a hall manager is given their halls.
 */
export default function ManageBuildingDialog({ token, building, onDone, onClose }: ManageBuildingDialogProps) {
  const editing = Boolean(building)
  const [name, setName] = useState(building?.name ?? '')
  const [location, setLocation] = useState(building?.location ?? '')
  const [managerId, setManagerId] = useState(building?.managerId ?? '')
  const [managers, setManagers] = useState<UserListItem[] | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let cancelled = false
    listUsers(token, { role: 'HallManager' })
      .then(({ items }) => {
        if (!cancelled) setManagers(items)
      })
      .catch((e: Error) => {
        if (!cancelled) setLoadError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token])

  // The current manager may no longer have the role; keep them selectable so saving changes nothing by accident.
  const currentMissing =
    building?.managerId && managers && !managers.some((m) => m.id === building.managerId)
      ? { id: building.managerId, label: `${building.managerName ?? 'Current manager'} (current)` }
      : null

  async function save(event: FormEvent) {
    event.preventDefault()
    const found: Errors = {}
    if (!name.trim()) found.name = 'Enter the building name.'
    else if (name.trim().length > 100) found.name = 'The name can have at most 100 characters.'
    if (location.trim().length > 200) found.location = 'The location can have at most 200 characters.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { name: name.trim(), location: location.trim() || null, managerId: managerId || null }
    try {
      if (building) await updateBuilding(token, building.id, request)
      else await createBuilding(token, request)
      onDone(`${editing ? 'Updated' : 'Added'} ${request.name}.`)
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          name: e.fieldError('name'),
          location: e.fieldError('location'),
          manager: e.fieldError('managerId'),
          form:
            e.code === 'DUPLICATE'
              ? 'A building with this name already exists.'
              : Object.keys(e.fieldErrors).length > 0
                ? undefined
                : e.message,
        })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  return (
    <Dialog
      title="Manage building"
      description="The hall manager can change the halls, equipment and maintenance of this building. Administrators can change any."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage building">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field required label="Building" error={errors.name}>
          {(input) => <input {...input} value={name} onChange={(e) => setName(e.target.value)} />}
        </Field>

        <Field label="Location (optional)" error={errors.location}>
          {(input) => (
            <input
              {...input}
              placeholder="Faculty of Information Technology, Katubedda"
              value={location}
              onChange={(e) => setLocation(e.target.value)}
            />
          )}
        </Field>

        <Field label="Hall manager" error={errors.manager}>
          {(input) => (
            <select {...input} value={managerId} disabled={!managers} onChange={(e) => setManagerId(e.target.value)}>
              <option value="">{managers ? 'No manager yet' : 'Loading hall managers…'}</option>
              {currentMissing && <option value={currentMissing.id}>{currentMissing.label}</option>}
              {(managers ?? []).map((m) => (
                <option key={m.id} value={m.id}>
                  {m.fullName} · {m.email}
                </option>
              ))}
            </select>
          )}
        </Field>
        {loadError && <p className="coord-error">{loadError}</p>}
        {managers?.length === 0 && (
          <p className="coord-muted">
            No account has the Hall Manager role yet. Create one in Users &amp; Access, then come back.
          </p>
        )}

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save building
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
