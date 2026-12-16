import { useEffect, useMemo, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchHallDashboard } from '../../services/hallDashboardService'
import type { DisplacedSessions, HallDashboard } from '../../services/hallDashboardService'
import { listMaintenance } from '../../services/hallsService'
import type { Maintenance } from '../../services/hallsService'
import RelocationDialog from '../hallManager/RelocationDialog'
import MaintenanceDetailsDialog from './MaintenanceDetailsDialog'
import RecordMaintenanceDialog from './RecordMaintenanceDialog'
import { maintenanceStatus, maintenanceStatusLabels, whenText } from './hallsText'
import type { MaintenanceStatus } from './hallsText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './HallsPages.css'

/** Closures that ended up to this many days ago are still listed. */
const DAYS_OF_HISTORY = 90

interface Data {
  dashboard: HallDashboard
  records: Maintenance[]
}

type Dialog =
  | { kind: 'record' }
  | { kind: 'details'; record: Maintenance }
  | { kind: 'move'; closure: DisplacedSessions }
  | null

const badgeClass: Record<MaintenanceStatus, string> = {
  ACTIVE: 'coord-badge coord-badge-warning',
  UPCOMING: 'coord-badge coord-badge-info',
  COMPLETED: 'coord-badge halls-badge-done',
}

/** Screen 24: when halls are closed, why, and which classes that affects. */
export default function MaintenancePage() {
  const { token } = useAuth()
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState<Dialog>(null)
  const [hallId, setHallId] = useState('')
  const [status, setStatus] = useState('')

  useEffect(() => {
    if (!token) return
    let cancelled = false
    const since = new Date(Date.now() - DAYS_OF_HISTORY * 24 * 60 * 60 * 1000).toISOString()
    Promise.all([fetchHallDashboard(token), listMaintenance(token, { from: since })])
      .then(([dashboard, records]) => {
        if (!cancelled) setData({ dashboard, records })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, reload])

  const halls = useMemo(() => data?.dashboard.halls ?? [], [data])

  /** Records for the halls this person looks after, newest closure first. */
  const rows = useMemo(() => {
    if (!data) return []
    const mine = new Set(halls.map((h) => h.hallId))
    const affected = new Map(data.dashboard.displacedSessions.map((d) => [d.maintenanceId, d.classesAffected]))
    return data.records
      .filter((r) => mine.has(r.hallId))
      .map((r) => ({ record: r, status: maintenanceStatus(r.startsAt, r.endsAt), affected: affected.get(r.id) ?? 0 }))
      .sort((a, b) => b.record.startsAt.localeCompare(a.record.startsAt))
  }, [data, halls])

  const shown = rows.filter((r) => (!hallId || r.record.hallId === hallId) && (!status || r.status === status))
  const count = (s: MaintenanceStatus) => rows.filter((r) => r.status === s).length
  const classesAffected = rows
    .filter((r) => r.status !== 'COMPLETED')
    .reduce((sum, r) => sum + r.affected, 0)

  function done(text: string) {
    setDialog(null)
    setMessage(text)
    setReload((n) => n + 1)
  }

  return (
    <>
      <PageHeader title="Hall Maintenance" subtitle="Record closures and move the classes they affect" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!data && !error && <p role="status">Loading maintenance…</p>}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {data && (
          <>
            <section aria-label="Summary" className="coord-stats coord-stats-3">
              <div className="coord-card">
                <p className="coord-stat-value coord-stat-value-warning">{count('ACTIVE')}</p>
                <p className="coord-stat-label">Closed now</p>
              </div>
              <div className="coord-card">
                <p className="coord-stat-value">{count('UPCOMING')}</p>
                <p className="coord-stat-label">Upcoming closures</p>
              </div>
              <div className={`coord-card${classesAffected > 0 ? ' coord-stat-alert' : ''}`}>
                <p className="coord-stat-value">{classesAffected}</p>
                <p className="coord-stat-label">Classes affected</p>
              </div>
            </section>

            <section className="coord-card" aria-labelledby="maintenance-title">
              <div className="coord-card-head">
                <h2 id="maintenance-title" className="coord-card-title">
                  Maintenance records
                </h2>
                <button
                  type="button"
                  className="coord-button-primary"
                  onClick={() => {
                    setMessage(null)
                    setDialog({ kind: 'record' })
                  }}
                >
                  + Record maintenance
                </button>
              </div>

              <div className="halls-filters halls-filters-2">
                <label className="coord-field">
                  <span>Hall</span>
                  <select value={hallId} onChange={(e) => setHallId(e.target.value)}>
                    <option value="">All halls</option>
                    {halls.map((h) => (
                      <option key={h.hallId} value={h.hallId}>
                        {h.name}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="coord-field">
                  <span>Status</span>
                  <select value={status} onChange={(e) => setStatus(e.target.value)}>
                    <option value="">All statuses</option>
                    {(Object.keys(maintenanceStatusLabels) as MaintenanceStatus[]).map((s) => (
                      <option key={s} value={s}>
                        {maintenanceStatusLabels[s]}
                      </option>
                    ))}
                  </select>
                </label>
              </div>

              {rows.length === 0 && <p className="coord-muted">No maintenance has been recorded yet.</p>}
              {rows.length > 0 && shown.length === 0 && (
                <p className="coord-muted">No maintenance matches these filters.</p>
              )}

              {shown.length > 0 && (
                <div className="coord-table-wrapper">
                  <table className="coord-table coord-table-figma" aria-label="Maintenance records">
                    <thead>
                      <tr>
                        <th scope="col">Hall</th>
                        <th scope="col">Maintenance window</th>
                        <th scope="col">Reason</th>
                        <th scope="col">Affected sessions</th>
                        <th scope="col">Status</th>
                        <th scope="col">Action</th>
                      </tr>
                    </thead>
                    <tbody>
                      {shown.map(({ record, status: s, affected }) => (
                        <tr key={record.id}>
                          <td>{record.hallName}</td>
                          <td>
                            {whenText(record.startsAt)}
                            <br />
                            <span className="coord-muted">to {whenText(record.endsAt)}</span>
                          </td>
                          <td>{record.reason}</td>
                          <td>{s === 'COMPLETED' ? '—' : affected}</td>
                          <td>
                            <span className={badgeClass[s]}>{maintenanceStatusLabels[s]}</span>
                          </td>
                          <td>
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Details for ${record.hallName}, ${record.reason}`}
                              onClick={() => {
                                setMessage(null)
                                setDialog({ kind: 'details', record })
                              }}
                            >
                              Details
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          </>
        )}
      </div>

      {dialog?.kind === 'record' && token && (
        <RecordMaintenanceDialog
          token={token}
          halls={halls}
          onClose={() => setDialog(null)}
          onDone={(recorded) => {
            const n = recorded.affectedClasses?.length ?? 0
            setMessage(
              `Recorded maintenance for ${recorded.hallName}. ` +
                (n === 0 ? 'No upcoming class is affected.' : `${n} upcoming class${n === 1 ? ' is' : 'es are'} affected.`),
            )
            setReload((c) => c + 1)
            // Show the affected classes straight away, so they can be moved.
            setDialog(n > 0 ? { kind: 'details', record: recorded } : null)
          }}
        />
      )}
      {dialog?.kind === 'details' && token && (
        <MaintenanceDetailsDialog
          token={token}
          record={dialog.record}
          onMove={(closure) => setDialog({ kind: 'move', closure })}
          onDeleted={done}
          onClose={() => setDialog(null)}
        />
      )}
      {dialog?.kind === 'move' && token && (
        <RelocationDialog token={token} closure={dialog.closure} onDone={done} onClose={() => setDialog(null)} />
      )}
    </>
  )
}
