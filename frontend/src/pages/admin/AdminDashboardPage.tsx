import { Link } from 'react-router'
import PageHeader from '../../components/layout/PageHeader'
import {
  dataNote,
  recentActivity,
  setupAreas,
  statCards,
} from './adminDashboardData'
import './AdminDashboardPage.css'

export default function AdminDashboardPage() {
  return (
    <>
      <PageHeader
        title="Administrator Dashboard"
        subtitle="Manage academic setup, access and system records"
      />

      <div className="page-body admin-dashboard">
        <section aria-label="Summary" className="admin-stats">
          {statCards.map((card) => (
            <article key={card.label} className="admin-card admin-stat">
              <p className="admin-stat-value">{card.value}</p>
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
                {setupAreas.map((row) => (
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
          <p>{recentActivity}</p>
        </section>

        <p className="admin-data-note">{dataNote}</p>
      </div>
    </>
  )
}
