import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { listAuditEntries } from '../../services/auditService'
import type { AuditAction, AuditEntry } from '../../services/auditService'
import { actionLabels, auditTime, entityTypeLabel, entityTypeLabels, fieldLabel } from './auditText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './AuditLogPage.css'

const PAGE_SIZE = 25

const actionBadges: Record<AuditAction, string> = {
  CREATE: 'coord-badge coord-badge-ok',
  UPDATE: 'coord-badge coord-badge-info',
  DELETE: 'coord-badge coord-badge-blocking',
}

const noFilters = { search: '', entityType: '', action: '', from: '', to: '' }

interface Loaded {
  key: string
  items: AuditEntry[]
  total: number
}

/** Who created, changed or deleted what, newest first. Admins can read it; nobody can edit it. */
export default function AuditLogPage() {
  const { token } = useAuth()
  const [filters, setFilters] = useState(noFilters)
  const [page, setPage] = useState(1)
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [error, setError] = useState<{ key: string; message: string } | null>(null)

  const key = JSON.stringify([filters, page])

  useEffect(() => {
    if (!token) return
    let cancelled = false
    // Wait a moment while the admin is typing in the search box.
    const timer = setTimeout(() => {
      listAuditEntries(token, filters, page, PAGE_SIZE)
        .then(({ items, total }) => {
          if (!cancelled) setLoaded({ key, items, total })
        })
        .catch((e: Error) => {
          if (!cancelled) setError({ key, message: e.message })
        })
    }, 250)
    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [token, filters, page, key])

  function set(name: keyof typeof noFilters, value: string) {
    setFilters((f) => ({ ...f, [name]: value }))
    setPage(1)
  }

  const pages = Math.max(1, Math.ceil((loaded?.total ?? 0) / PAGE_SIZE))
  const filtered = Object.values(filters).some(Boolean)

  return (
    <>
      <PageHeader title="Audit Log" subtitle="Who changed what, and when" />

      <div className="page-body coord-page">
        <section className="coord-card" aria-label="Changes">
          <div className="audit-filters">
            <label className="coord-field">
              <span>Search</span>
              <input
                type="search"
                placeholder="Person or record"
                value={filters.search}
                onChange={(e) => set('search', e.target.value)}
              />
            </label>
            <label className="coord-field">
              <span>Record</span>
              <select value={filters.entityType} onChange={(e) => set('entityType', e.target.value)}>
                <option value="">All records</option>
                {Object.entries(entityTypeLabels).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>Action</span>
              <select value={filters.action} onChange={(e) => set('action', e.target.value)}>
                <option value="">All actions</option>
                {Object.entries(actionLabels).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>From</span>
              <input type="date" value={filters.from} onChange={(e) => set('from', e.target.value)} />
            </label>
            <label className="coord-field">
              <span>To</span>
              <input type="date" value={filters.to} onChange={(e) => set('to', e.target.value)} />
            </label>
          </div>

          {error?.key === key && (
            <p role="alert" className="coord-error">
              {error.message}
            </p>
          )}
          {!loaded && !error && <p role="status">Loading the audit log…</p>}
          {loaded?.items.length === 0 && (
            <p className="coord-muted">{filtered ? 'No changes match these filters.' : 'No changes recorded yet.'}</p>
          )}

          {loaded && loaded.items.length > 0 && (
            <>
              <div className="coord-table-wrapper">
                <table className="coord-table coord-table-figma audit-table" aria-label="Audit log">
                  <thead>
                    <tr>
                      <th scope="col">When</th>
                      <th scope="col">Person</th>
                      <th scope="col">Action</th>
                      <th scope="col">Record</th>
                      <th scope="col">Details</th>
                    </tr>
                  </thead>
                  <tbody>
                    {loaded.items.map((entry) => (
                      <tr key={entry.id}>
                        <td className="audit-when">{auditTime(entry.occurredAt)}</td>
                        <td>{entry.actorName}</td>
                        <td>
                          <span className={actionBadges[entry.action]}>{actionLabels[entry.action]}</span>
                        </td>
                        <td>
                          {entry.entityName}
                          <span className="audit-type">{entityTypeLabel(entry.entityType)}</span>
                        </td>
                        <td>
                          <Changes entry={entry} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="audit-pages">
                <button type="button" className="coord-button" disabled={page === 1} onClick={() => setPage(page - 1)}>
                  Newer
                </button>
                <span className="coord-muted">
                  Page {page} of {pages}
                </span>
                <button
                  type="button"
                  className="coord-button"
                  disabled={page >= pages}
                  onClick={() => setPage(page + 1)}
                >
                  Older
                </button>
              </div>
            </>
          )}
        </section>
      </div>
    </>
  )
}

/** A change lists its fields; a new record keeps its many values behind a "Show" link. */
function Changes({ entry }: { entry: AuditEntry }) {
  if (entry.changes.length === 0) return <>—</>

  const list = (
    <ul className="audit-changes">
      {entry.changes.map((c) => (
        <li key={c.field}>
          <strong>{fieldLabel(c.field)}:</strong>{' '}
          {entry.action === 'CREATE' ? c.to : `${c.from ?? 'empty'} → ${c.to ?? 'empty'}`}
        </li>
      ))}
    </ul>
  )

  return entry.action === 'CREATE' ? (
    <details>
      <summary>Show values</summary>
      {list}
    </details>
  ) : (
    list
  )
}
