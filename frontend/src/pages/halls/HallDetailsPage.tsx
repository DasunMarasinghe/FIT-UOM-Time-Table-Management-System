import { useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  getHall,
  listEquipmentTypes,
  listHallAvailability,
  listHallEquipment,
  removeHallAvailability,
  removeHallEquipment,
} from '../../services/hallsService'
import type { EquipmentType, Hall, HallAvailability, HallEquipment } from '../../services/hallsService'
import { hhmm, shortDate } from '../student/studentDates'
import HallAvailabilityDialog from './HallAvailabilityDialog'
import ManageEquipmentDialog from './ManageEquipmentDialog'
import { conditionLabels, dayLabels, dayOrder } from './hallsText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './HallsPages.css'

interface Data {
  hall: Hall
  equipment: HallEquipment[]
  availability: HallAvailability[]
  types: EquipmentType[]
}

type Dialog =
  | { kind: 'equipment'; record?: HallEquipment }
  | { kind: 'availability'; record?: HallAvailability }
  | null

const conditionBadge = {
  WORKING: 'coord-badge coord-badge-ok',
  NEEDS_REPAIR: 'coord-badge coord-badge-warning',
  OUT_OF_ORDER: 'coord-badge coord-badge-blocking',
} as const

/** "Always", "From 1 Jan 2027", "Until 30 Jun 2027" or "1 Jan 2027 to 30 Jun 2027". */
function effectiveText(w: HallAvailability) {
  if (w.effectiveFrom && w.effectiveTo) return `${shortDate(w.effectiveFrom)} to ${shortDate(w.effectiveTo)}`
  if (w.effectiveFrom) return `From ${shortDate(w.effectiveFrom)}`
  if (w.effectiveTo) return `Until ${shortDate(w.effectiveTo)}`
  return 'Always'
}

/** Screen 36: one hall's size and type, its equipment, and the hours it is open. */
export default function HallDetailsPage() {
  const { token } = useAuth()
  const { hallId = '' } = useParams()
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState<Dialog>(null)

  useEffect(() => {
    if (!token || !hallId) return
    let cancelled = false
    Promise.all([
      getHall(token, hallId),
      listHallEquipment(token, hallId),
      listHallAvailability(token, hallId),
      listEquipmentTypes(token),
    ])
      .then(([hall, equipment, availability, types]) => {
        if (!cancelled) setData({ hall, equipment, availability, types })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, hallId, reload])

  const windows = useMemo(
    () =>
      [...(data?.availability ?? [])].sort(
        (a, b) => dayOrder.indexOf(a.dayOfWeek) - dayOrder.indexOf(b.dayOfWeek) || a.startTime.localeCompare(b.startTime),
      ),
    [data],
  )
  const equipment = useMemo(
    () => [...(data?.equipment ?? [])].sort((a, b) => a.equipmentName.localeCompare(b.equipmentName)),
    [data],
  )

  function done(text: string) {
    setDialog(null)
    setMessage(text)
    setReload((n) => n + 1)
  }

  async function removeEquipment(record: HallEquipment) {
    if (!token || !data) return
    if (!window.confirm(`Remove ${record.equipmentName} from ${data.hall.name}?`)) return
    try {
      await removeHallEquipment(token, data.hall.id, record.id)
      done(`Removed ${record.equipmentName} from ${data.hall.name}.`)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  async function removeWindow(record: HallAvailability) {
    if (!token || !data) return
    const label = `${dayLabels[record.dayOfWeek]} ${hhmm(record.startTime)}–${hhmm(record.endTime)}`
    if (!window.confirm(`Remove the ${label} window of ${data.hall.name}?`)) return
    try {
      await removeHallAvailability(token, data.hall.id, record.id)
      done(`Removed the ${label} window of ${data.hall.name}.`)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <>
      <PageHeader title="Hall Details" subtitle={data ? `${data.hall.name} · ${data.hall.buildingName}` : 'Equipment and availability'} />

      <div className="page-body coord-page">
        <div>
          <Link className="coord-link" to="/halls">
            ← Halls &amp; Buildings
          </Link>
        </div>

        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!data && !error && <p role="status">Loading hall…</p>}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {data && (
          <>
            <section className="coord-card" aria-label="Hall summary">
              <dl className="halls-facts">
                <div>
                  <dt>Hall</dt>
                  <dd>{data.hall.name}</dd>
                </div>
                <div>
                  <dt>Building</dt>
                  <dd>{data.hall.buildingName}</dd>
                </div>
                <div>
                  <dt>Capacity</dt>
                  <dd>{data.hall.capacity} seats</dd>
                </div>
                <div>
                  <dt>Type</dt>
                  <dd>{data.hall.hallType === 'COMPUTER_LAB' ? 'Computer lab' : 'Lecture hall'}</dd>
                </div>
              </dl>
              <p className="halls-suitability-text">
                Closing the hall for repairs? <Link to="/hall/maintenance">Record maintenance</Link>
              </p>
            </section>

            <section className="coord-card" aria-labelledby="equipment-title">
              <div className="coord-card-head">
                <h2 id="equipment-title" className="coord-card-title">
                  Equipment
                </h2>
                <button
                  type="button"
                  className="coord-button-primary"
                  onClick={() => {
                    setMessage(null)
                    setDialog({ kind: 'equipment' })
                  }}
                >
                  + Add equipment
                </button>
              </div>

              {equipment.length === 0 ? (
                <p className="coord-muted">No equipment is recorded for this hall.</p>
              ) : (
                <div className="coord-table-wrapper">
                  <table className="coord-table coord-table-figma" aria-label="Equipment">
                    <thead>
                      <tr>
                        <th scope="col">Equipment</th>
                        <th scope="col">Quantity</th>
                        <th scope="col">Condition</th>
                        <th scope="col">Action</th>
                      </tr>
                    </thead>
                    <tbody>
                      {equipment.map((e) => (
                        <tr key={e.id}>
                          <td>{e.equipmentName}</td>
                          <td>{e.quantity}</td>
                          <td>
                            <span className={conditionBadge[e.condition]}>{conditionLabels[e.condition]}</span>
                          </td>
                          <td className="halls-row-actions">
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Edit ${e.equipmentName}`}
                              onClick={() => {
                                setMessage(null)
                                setDialog({ kind: 'equipment', record: e })
                              }}
                            >
                              Edit
                            </button>
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Remove ${e.equipmentName}`}
                              onClick={() => void removeEquipment(e)}
                            >
                              Remove
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>

            <section className="coord-card" aria-labelledby="availability-title">
              <div className="coord-card-head">
                <h2 id="availability-title" className="coord-card-title">
                  Availability
                </h2>
                <button
                  type="button"
                  className="coord-button-primary"
                  onClick={() => {
                    setMessage(null)
                    setDialog({ kind: 'availability' })
                  }}
                >
                  + Set availability
                </button>
              </div>

              {windows.length === 0 ? (
                <p className="coord-muted">No opening hours are set, so the hall is open all day.</p>
              ) : (
                <div className="coord-table-wrapper">
                  <table className="coord-table coord-table-figma" aria-label="Availability">
                    <thead>
                      <tr>
                        <th scope="col">Day</th>
                        <th scope="col">Hours</th>
                        <th scope="col">Availability</th>
                        <th scope="col">Effective dates</th>
                        <th scope="col">Action</th>
                      </tr>
                    </thead>
                    <tbody>
                      {windows.map((w) => (
                        <tr key={w.id}>
                          <td>{dayLabels[w.dayOfWeek]}</td>
                          <td>
                            {hhmm(w.startTime)}–{hhmm(w.endTime)}
                          </td>
                          <td>
                            {w.available ? (
                              <span className="coord-badge coord-badge-ok">Open</span>
                            ) : (
                              <span className="coord-badge coord-badge-warning">Closed</span>
                            )}
                          </td>
                          <td>{effectiveText(w)}</td>
                          <td className="halls-row-actions">
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Edit ${dayLabels[w.dayOfWeek]} ${hhmm(w.startTime)}`}
                              onClick={() => {
                                setMessage(null)
                                setDialog({ kind: 'availability', record: w })
                              }}
                            >
                              Edit
                            </button>
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Remove ${dayLabels[w.dayOfWeek]} ${hhmm(w.startTime)}`}
                              onClick={() => void removeWindow(w)}
                            >
                              Remove
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
              <p className="halls-suitability-text">
                On a day with open hours, a class must fit inside one of them. A closed window blocks those times.
              </p>
            </section>
          </>
        )}
      </div>

      {dialog?.kind === 'equipment' && token && data && (
        <ManageEquipmentDialog
          token={token}
          hall={data.hall}
          types={data.types}
          current={data.equipment}
          record={dialog.record}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
      {dialog?.kind === 'availability' && token && data && (
        <HallAvailabilityDialog
          token={token}
          hall={data.hall}
          record={dialog.record}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
    </>
  )
}
