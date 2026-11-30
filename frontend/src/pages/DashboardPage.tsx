import { useAuth } from '../auth/useAuth'
import { Roles, hasRole } from '../auth/roles'
import PageHeader from '../components/layout/PageHeader'
import AdminDashboardPage from './admin/AdminDashboardPage'

export default function DashboardPage() {
  const { user } = useAuth()

  if (hasRole(user, Roles.Admin)) {
    return <AdminDashboardPage />
  }

  return (
    <>
      <PageHeader title="Dashboard" />
      <div className="page-body">
        <p>Welcome to the UOM FIT Timetable Management System.</p>
      </div>
    </>
  )
}
