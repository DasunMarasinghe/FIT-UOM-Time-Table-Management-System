import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchAdminDashboard } from '../../services/meService'
import type { AdminDashboard } from '../../services/meService'
import { setupAreas, statCards } from './adminDashboardData'
import './AdminDashboardPage.css'

export default function AdminDashboardPage() {
  const { token } = useAuth()
  const [data, setData] = useState<AdminDashboard | null>(null)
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
          <p>Administrative changes are not recorded yet. They will appear here with the audit log.</p>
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
