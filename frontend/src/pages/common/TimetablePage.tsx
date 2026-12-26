import { Navigate } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'

export default function TimetablePage() {
  const { user } = useAuth()

  // Students and their representatives have their own batch timetable.
  if (hasRole(user, Roles.Student) || hasRole(user, Roles.StudentRep)) {
    return <Navigate to="/student/timetable" replace />
  }

  // Lecturers see their own classes.
  if (hasRole(user, Roles.Lecturer) && !hasRole(user, Roles.Coordinator) && !hasRole(user, Roles.Admin)) {
    return <Navigate to="/lecturer/timetable" replace />
  }

  // Coordinators and admins plan the timetable.
  if (hasRole(user, Roles.Coordinator) || hasRole(user, Roles.Admin)) {
    return <Navigate to="/coordinator/timetable" replace />
  }

  // Notices about a hall's classes link here.
  if (hasRole(user, Roles.HallManager)) {
    return <Navigate to="/hall/timetable" replace />
  }

  return (
    <>
      <PageHeader title="Timetable" />
      <div className="page-body">
        <p>Your semester timetable will appear here.</p>
      </div>
    </>
  )
}
