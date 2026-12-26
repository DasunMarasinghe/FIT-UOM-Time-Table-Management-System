import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'
import AdminDashboardPage from '../admin/AdminDashboardPage'
import CoordinatorDashboardPage from '../coordinator/CoordinatorDashboardPage'
import HallManagerDashboardPage from '../hallManager/HallManagerDashboardPage'
import LecturerDashboardPage from '../lecturer/LecturerDashboardPage'
import StudentDashboardPage from '../student/StudentDashboardPage'

export default function DashboardPage() {
  const { user } = useAuth()

  if (hasRole(user, Roles.Admin)) {
    return <AdminDashboardPage />
  }

  if (hasRole(user, Roles.Coordinator)) {
    return <CoordinatorDashboardPage />
  }

  if (hasRole(user, Roles.Student) || hasRole(user, Roles.StudentRep)) {
    return <StudentDashboardPage />
  }

  if (hasRole(user, Roles.Lecturer)) {
    return <LecturerDashboardPage />
  }

  if (hasRole(user, Roles.HallManager)) {
    return <HallManagerDashboardPage />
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
