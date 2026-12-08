import { Navigate, Route, Routes } from 'react-router'
import AppLayout from '../components/layout/AppLayout'
import PageHeader from '../components/layout/PageHeader'
import ProtectedRoute from '../auth/ProtectedRoute'
import { Roles } from '../auth/roles'
import ComingSoonPage from '../pages/common/ComingSoonPage'
import DashboardPage from '../pages/common/DashboardPage'
import TimetablePage from '../pages/common/TimetablePage'
import LoginPage from '../pages/auth/LoginPage'
import UsersPage from '../pages/admin/UsersPage'
import PlannerPage from '../pages/coordinator/PlannerPage'
import ProblemsPage from '../pages/coordinator/ProblemsPage'
import UnscheduledPage from '../pages/coordinator/UnscheduledPage'
import StudentNotificationsPage from '../pages/student/StudentNotificationsPage'
import StudentTimetablePage from '../pages/student/StudentTimetablePage'

const adminPages = [
  { path: 'academic-data', title: 'Academic Data' },
  { path: 'lecturers', title: 'Lecturers' },
  { path: 'halls', title: 'Halls & Buildings' },
  { path: 'calendar', title: 'Academic Calendar' },
  { path: 'reports', title: 'Reports' },
  { path: 'audit-log', title: 'Audit Log' },
]

export default function AppRoutes() {
  return (
    <Routes>
      <Route path="/" element={<Navigate to="/login" replace />} />
      <Route path="/login" element={<LoginPage />} />

      <Route element={<ProtectedRoute />}>
        <Route element={<AppLayout />}>
          <Route path="/dashboard" element={<DashboardPage />} />
          <Route path="/timetable" element={<TimetablePage />} />
          <Route
            path="/account"
            element={<ComingSoonPage title="Account & notifications" />}
          />

          <Route path="/admin" element={<ProtectedRoute role={Roles.Admin} />}>
            <Route path="users" element={<UsersPage />} />
            {adminPages.map((page) => (
              <Route
                key={page.path}
                path={page.path}
                element={<ComingSoonPage title={page.title} />}
              />
            ))}
          </Route>

          <Route
            path="/coordinator"
            element={<ProtectedRoute anyOf={[Roles.Coordinator, Roles.Admin]} />}
          >
            <Route path="timetable" element={<PlannerPage />} />
            <Route path="problems" element={<ProblemsPage />} />
            <Route path="unscheduled" element={<UnscheduledPage />} />
          </Route>

          <Route path="/student" element={<ProtectedRoute role={Roles.Student} />}>
            <Route path="timetable" element={<StudentTimetablePage />} />
            <Route path="notifications" element={<StudentNotificationsPage />} />
          </Route>

          <Route
            path="*"
            element={
              <>
                <PageHeader title="Page not found" />
                <div className="page-body">
                  <p>Please choose a page from the navigation.</p>
                </div>
              </>
            }
          />
        </Route>
      </Route>
    </Routes>
  )
}
