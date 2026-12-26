import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchAdminDashboard } from '../../services/meService'
import type { AdminDashboard } from '../../services/meService'
import { listAuditEntries } from '../../services/auditService'
import type { AuditEntry } from '../../services/auditService'
import { auditSummary, auditTime } from './auditText'
import { setupAreas, statCards } from './adminDashboardData'
import './AdminDashboardPage.css'

/** How many recent changes the dashboard lists. */
const RECENT_CHANGES = 5

export default function AdminDashboardPage() {
  const { token } = useAuth()
  const [data, setData] = useState<AdminDashboard | null>(null)
  const [recent, setRecent] = useState<AuditEntry[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    let stopped = false
    fetchAdminDashboard(token)
      .then((found) => {
        if (!stopped) setData(found)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    listAuditEntries(token, {}, 1, RECENT_CHANGES)
      .then(({ items }) => {
        if (!stopped) setRecent(items)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token])

  return (
    <>
      <PageHeader
        title="Administrator Dashboard"
        subtitle="Manage academic setup, access and system records"
      />

      <div className="page-body admin-dashboard">
        {error && <p role="alert">{error}</p>}

        <section aria-label="Summary" className="admin-stats">
          {statCards(data).map((card) => (
            <article key={card.label} className="admin-card admin-stat">
              <p className="admin-stat-value">{card.value ?? '…'}</p>
              <p className="admin-stat-label">{card.label}</p>
            </article>
          ))}
        </section>

        <section
          className="admin-card admin-setup"
          aria-labelledby="admin-setup-title"
        >
          <h2 id="admin-setup-title" className="admin-card-title">
            Academic setup overview
          </h2>

          <div className="admin-table-wrapper">
            <table className="admin-table">
              <thead>
                <tr>
                  <th scope="col">Area</th>
                  <th scope="col">Current status</th>
                  <th scope="col">Action</th>
                </tr>
              </thead>
              <tbody>
                {setupAreas(data).map((row) => (
                  <tr key={row.area}>
                    <td>{row.area}</td>
                    <td>{row.status}</td>
                    <td>
                      <Link to={row.actionTo} className="admin-table-link">
                        {row.actionLabel}
                      </Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>

        <section
          className="admin-card admin-activity"
          aria-labelledby="admin-activity-title"
        >
          <h2 id="admin-activity-title" className="admin-card-title-small">
            Recent administrative activity
          </h2>
          {recent?.length === 0 && <p>No changes recorded yet.</p>}
          {recent && recent.length > 0 && (
            <ul className="admin-activity-list">
              {recent.map((entry) => (
                <li key={entry.id}>
                  <span>{auditSummary(entry)}</span>
                  <span className="admin-activity-by">
                    {entry.actorName}, {auditTime(entry.occurredAt)}
                  </span>
                </li>
              ))}
            </ul>
          )}
          <Link to="/admin/audit-log" className="admin-table-link">
            Open the audit log
          </Link>
        </section>

        {data && (
          <p className="admin-data-note">
            {data.activeSemester ? data.activeSemester.name : 'No active semester'}
          </p>
        )}
      </div>
    </>
  )
}
