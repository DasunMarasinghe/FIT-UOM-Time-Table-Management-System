import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { addHallEquipmentRecord, updateHallEquipment } from '../../services/hallsService'
import type { EquipmentCondition, EquipmentType, Hall, HallEquipment } from '../../services/hallsService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { conditionLabels } from './hallsText'
import { MAX_COUNT } from '../../constants/limits'

interface ManageEquipmentDialogProps {
  token: string
  hall: Hall
  /** Every kind of equipment that exists. */
  types: EquipmentType[]
  /** The hall's current equipment, so a kind already there is not offered twice. */
  current: HallEquipment[]
  /** Set when editing one item. */
  record?: HallEquipment
  onDone: (message: string) => void
  onClose: () => void
}

type Errors = Partial<Record<'equipment' | 'quantity' | 'form', string>>

/** Figma 36 "Manage equipment": which equipment, how many, and whether it works. */
export default function ManageEquipmentDialog({
  token,
  hall,
  types,
  current,
  record,
  onDone,
  onClose,
}: ManageEquipmentDialogProps) {
  const editing = Boolean(record)
  const [equipmentId, setEquipmentId] = useState(record?.equipmentId ?? '')
  const [quantity, setQuantity] = useState(String(record?.quantity ?? 1))
  const [condition, setCondition] = useState<EquipmentCondition>(record?.condition ?? 'WORKING')
  const [errors, setErrors] = useState<Errors>({})
  const [busy, setBusy] = useState(false)

  const available = types.filter((t) => t.id === record?.equipmentId || !current.some((c) => c.equipmentId === t.id))

  async function save(event: FormEvent) {
    event.preventDefault()
    const count = Number(quantity)
    const found: Errors = {}
    if (!equipmentId) found.equipment = 'Choose the equipment.'
    if (!Number.isInteger(count) || count < 1 || count > 1000) {
      found.quantity = 'Enter a whole number from 1 to 1000.'
    }
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setBusy(true)
    const request = { equipmentId, quantity: count, condition }
    try {
      const saved = record
        ? await updateHallEquipment(token, hall.id, record.id, request)
        : await addHallEquipmentRecord(token, hall.id, request)
      onDone(`${editing ? 'Updated' : 'Added'} ${saved.equipmentName ?? 'the equipment'} in ${hall.name}.`)
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        setErrors({
          equipment: e.fieldError('equipmentId'),
          quantity: e.fieldError('quantity'),
          form:
            e.code === 'DUPLICATE'
              ? 'This hall already has that equipment. Edit it instead.'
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
      title="Manage equipment"
      description="Only equipment in working order counts when a class needs it."
      onClose={onClose}
    >
      <form onSubmit={(e) => void save(e)} noValidate aria-label="Manage equipment">
        {errors.form && (
          <p role="alert" className="coord-error">
            {errors.form}
          </p>
        )}

        <Field label="Hall">{(input) => <input {...input} readOnly value={hall.name} />}</Field>

        <Field required label="Equipment" error={errors.equipment}>
          {(input) => (
            <select
              {...input}
              value={equipmentId}
              disabled={editing}
              onChange={(e) => setEquipmentId(e.target.value)}
            >
              <option value="">Choose the equipment</option>
              {available.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.name}
                </option>
              ))}
            </select>
          )}
        </Field>
        {!editing && available.length === 0 && (
          <p className="coord-muted">This hall already has every kind of equipment.</p>
        )}

        <div className="coord-form-grid">
          <Field required label="Quantity" error={errors.quantity}>
            {(input) => (
              <input
                {...input}
                type="number"
                min={1}
                max={MAX_COUNT}
                value={quantity}
                onChange={(e) => setQuantity(e.target.value)}
              />
            )}
          </Field>
          <Field required label="Condition">
            {(input) => (
              <select
                {...input}
                value={condition}
                onChange={(e) => setCondition(e.target.value as EquipmentCondition)}
              >
                {(Object.keys(conditionLabels) as EquipmentCondition[]).map((c) => (
                  <option key={c} value={c}>
                    {conditionLabels[c]}
                  </option>
                ))}
              </select>
            )}
          </Field>
        </div>

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy}>
            Save equipment
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
