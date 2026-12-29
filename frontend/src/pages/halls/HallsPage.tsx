import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { Roles, hasRole } from '../../auth/roles'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchHallDashboard } from '../../services/hallDashboardService'
import type { HallDashboard, HallState } from '../../services/hallDashboardService'
import { listBuildings } from '../../services/hallsService'
import type { Building } from '../../services/hallsService'
import ManageBuildingDialog from './ManageBuildingDialog'
import ManageHallDialog from './ManageHallDialog'
import MaintenanceOverviewDialog from './MaintenanceOverviewDialog'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './HallsPages.css'

interface Data {
  dashboard: HallDashboard
  buildings: Building[]
}

type Dialog =
  | { kind: 'manage'; hall?: HallState }
  | { kind: 'maintenance'; hall: HallState }
  | { kind: 'building'; building?: Building }
  | null

type SortKey = 'name' | 'capacity' | 'type' | 'status'

const typeLabel = (h: HallState) => (h.hallType === 'COMPUTER_LAB' ? 'Lab' : 'Lecture')

/** "Lecture · Projector" or "Lab · PCs / Projector". */
const typeAndEquipment = (h: HallState) => [typeLabel(h), h.equipment.join(' / ')].filter(Boolean).join(' · ')

const compare: Record<SortKey, (a: HallState, b: HallState) => number> = {
  name: (a, b) =>
    `${a.name} ${a.buildingName}`.localeCompare(`${b.name} ${b.buildingName}`, undefined, { numeric: true }),
  capacity: (a, b) => a.capacity - b.capacity,
  type: (a, b) => typeAndEquipment(a).localeCompare(typeAndEquipment(b)),
  status: (a, b) => a.status.localeCompare(b.status),
}

const columns: { key: SortKey; label: string }[] = [
  { key: 'name', label: 'Hall / Building' },
  { key: 'capacity', label: 'Capacity' },
  { key: 'type', label: 'Type / Equipment' },
  { key: 'status', label: 'Status' },
]

/** Screen 15: every hall (or the ones you manage), with its size, equipment and status today. */
export default function HallsPage() {
  const { token, user } = useAuth()
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState<Dialog>(null)
  const [buildingId, setBuildingId] = useState('')
  const [hallType, setHallType] = useState('')
  const [status, setStatus] = useState('')
  const [sort, setSort] = useState<{ key: SortKey; descending: boolean }>({ key: 'name', descending: false })

  useEffect(() => {
    if (!token) return
    let cancelled = false
    Promise.all([fetchHallDashboard(token), listBuildings(token)])
      .then(([dashboard, buildings]) => {
        if (!cancelled) setData({ dashboard, buildings })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, reload])

  const halls = useMemo(() => data?.dashboard.halls ?? [], [data])

  // A hall manager can add halls only to buildings they manage; an administrator, to any.
  const isAdmin = hasRole(user, Roles.Admin)
  const buildingsToChoose = useMemo(() => {
    const all = data?.buildings ?? []
    return isAdmin ? all : all.filter((b) => b.managerId === user?.id)
  }, [data, user, isAdmin])

  /** Only buildings that have a hall in the list. */
  const buildingsInUse = useMemo(() => {
    const seen = new Map(halls.map((h) => [h.buildingId, h.buildingName]))
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name))
  }, [halls])

  const shown = useMemo(() => {
    const matching = halls.filter(
      (h) =>
        (!buildingId || h.buildingId === buildingId) &&
        (!hallType || h.hallType === hallType) &&
        (!status || h.status === status),
    )
    const sorted = [...matching].sort(compare[sort.key])
    return sort.descending ? sorted.reverse() : sorted
  }, [halls, buildingId, hallType, status, sort])

  function sortBy(key: SortKey) {
    setSort((current) => ({ key, descending: current.key === key && !current.descending }))
  }

  function done(text: string) {
    setDialog(null)
    setMessage(text)
    setReload((n) => n + 1)
  }

  const stats = data
    ? [
        { label: 'Total halls', value: data.dashboard.managedHalls, className: '' },
        { label: 'Available', value: data.dashboard.availableHalls, className: ' halls-stat-ok' },
        { label: 'Under maintenance', value: data.dashboard.underMaintenance, className: ' coord-stat-value-warning' },
      ]
    : []

  const buildingsPage = usePagedRows(
    [...(data?.buildings ?? [])].sort((a, b) => a.name.localeCompare(b.name)),
    (building) => building.id,
  )
  const shownPage = usePagedRows(shown, (row) => row.hallId)

  return (
    <>
      <PageHeader title="Halls & Buildings" subtitle="Maintain hall capacity, type, equipment and availability" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!data && !error && <p role="status">Loading halls…</p>}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {data && (
          <>
            <section aria-label="Summary" className="coord-stats coord-stats-3">
              {stats.map((s) => (
                <div key={s.label} className="coord-card">
                  <p className={`coord-stat-value${s.className}`}>{s.value}</p>
                  <p className="coord-stat-label">{s.label}</p>
                </div>
              ))}
            </section>

            <section className="coord-card" aria-labelledby="halls-title">
              <div className="coord-card-head">
                <h2 id="halls-title" className="coord-card-title">
                  Hall directory
                </h2>
                <button
                  type="button"
                  className="coord-button-primary"
                  onClick={() => {
                    setMessage(null)
                    setDialog({ kind: 'manage' })
                  }}
                >
                  + Add Hall
                </button>
              </div>

              <div className="halls-filters">
                <label className="coord-field">
                  <span>Building</span>
                  <select value={buildingId} onChange={(e) => setBuildingId(e.target.value)}>
                    <option value="">All buildings</option>
                    {buildingsInUse.map((b) => (
                      <option key={b.id} value={b.id}>
                        {b.name}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="coord-field">
                  <span>Hall type</span>
                  <select value={hallType} onChange={(e) => setHallType(e.target.value)}>
                    <option value="">All hall types</option>
                    <option value="LECTURE_HALL">Lecture hall</option>
                    <option value="COMPUTER_LAB">Computer lab</option>
                  </select>
                </label>
                <label className="coord-field">
                  <span>Status</span>
                  <select value={status} onChange={(e) => setStatus(e.target.value)}>
                    <option value="">All statuses</option>
                    <option value="AVAILABLE">Available</option>
                    <option value="MAINTENANCE">Maintenance</option>
                  </select>
                </label>
              </div>

              {halls.length === 0 && <p className="coord-muted">There are no halls to show yet.</p>}
              {halls.length > 0 && shown.length === 0 && (
                <p className="coord-muted">No halls match these filters.</p>
              )}

              {shown.length > 0 && (
                <div className="coord-table-wrapper">
                  <table className="coord-table coord-table-figma" aria-label="Halls">
                    <thead>
                      <tr>
                        {columns.map((c) => (
                          <th
                            key={c.key}
                            scope="col"
                            aria-sort={
                              sort.key === c.key ? (sort.descending ? 'descending' : 'ascending') : 'none'
                            }
                          >
                            <button type="button" className="halls-sort" onClick={() => sortBy(c.key)}>
                              {c.label}
                              {sort.key === c.key && <span aria-hidden="true">{sort.descending ? '▼' : '▲'}</span>}
                            </button>
                          </th>
                        ))}
                        <th scope="col">Action</th>
                      </tr>
                    </thead>
                    <tbody>
                      {shownPage.rows.map((h) => (
                        <tr key={h.hallId}>
                          <td>
                            {h.name} · {h.buildingName}
                          </td>
                          <td>{h.capacity}</td>
                          <td>{typeAndEquipment(h)}</td>
                          <td>
                            {h.status === 'AVAILABLE' ? (
                              <span className="coord-badge coord-badge-ok">Available</span>
                            ) : (
                              <span className="coord-badge coord-badge-warning">Maintenance</span>
                            )}
                          </td>
                          <td>
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`${h.status === 'AVAILABLE' ? 'View details' : 'View maintenance'} for ${h.name}`}
                              onClick={() => {
                                setMessage(null)
                                setDialog(
                                  h.status === 'AVAILABLE'
                                    ? { kind: 'manage', hall: h }
                                    : { kind: 'maintenance', hall: h },
                                )
                              }}
                            >
                              {h.status === 'AVAILABLE' ? 'View details' : 'View maintenance'}
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                  <Pagination label="Hall pages" {...shownPage.pagination} />
                </div>
              )}
            </section>

            {isAdmin && (
              <section className="coord-card" aria-labelledby="buildings-title">
                <div className="coord-card-head">
                  <h2 id="buildings-title" className="coord-card-title">
                    Buildings
                  </h2>
                  <button
                    type="button"
                    className="coord-button-primary"
                    onClick={() => {
                      setMessage(null)
                      setDialog({ kind: 'building' })
                    }}
                  >
                    + Add building
                  </button>
                </div>

                {data.buildings.length === 0 ? (
                  <p className="coord-muted">No building has been added yet.</p>
                ) : (
                  <div className="coord-table-wrapper">
                    <table className="coord-table coord-table-figma" aria-label="Buildings">
                      <thead>
                        <tr>
                          <th scope="col">Building</th>
                          <th scope="col">Location</th>
                          <th scope="col">Halls</th>
                          <th scope="col">Hall manager</th>
                          <th scope="col">Action</th>
                        </tr>
                      </thead>
                      <tbody>
                        {buildingsPage.rows.map((b) => (
                            <tr key={b.id}>
                              <td>{b.name}</td>
                              <td>{b.location ?? '—'}</td>
                              <td>{b.hallCount}</td>
                              <td>
                                {b.managerName ?? (
                                  <span className="coord-badge coord-badge-warning">No manager</span>
                                )}
                              </td>
                              <td>
                                <button
                                  type="button"
                                  className="coord-link-button"
                                  aria-label={`Edit ${b.name}`}
                                  onClick={() => {
                                    setMessage(null)
                                    setDialog({ kind: 'building', building: b })
                                  }}
                                >
                                  Edit
                                </button>
                              </td>
                            </tr>
                          ))}
                      </tbody>
                    </table>
                    <Pagination label="Building pages" {...buildingsPage.pagination} />
                  </div>
                )}
              </section>
            )}

            <section className="coord-card" aria-labelledby="suitability-title">
              <h2 id="suitability-title" className="coord-card-title">
                Hall suitability
              </h2>
              <p className="halls-suitability-text">
                Capacity and availability are checked before a session is saved. Equipment requirements narrow
                free-slot search results.
              </p>
            </section>
          </>
        )}
      </div>

      {dialog?.kind === 'manage' && token && data && (
        <ManageHallDialog
          token={token}
          buildings={buildingsToChoose}
          hall={dialog.hall}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
      {dialog?.kind === 'building' && token && (
        <ManageBuildingDialog token={token} building={dialog.building} onDone={done} onClose={() => setDialog(null)} />
      )}
      {dialog?.kind === 'maintenance' && token && (
        <MaintenanceOverviewDialog token={token} hall={dialog.hall} onClose={() => setDialog(null)} />
      )}
    </>
  )
}
