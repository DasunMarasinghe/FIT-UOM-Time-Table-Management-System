import { Navigate, Route, Routes } from 'react-router'
import AppLayout from '../components/layout/AppLayout'
import PageHeader from '../components/layout/PageHeader'
import ProtectedRoute from '../auth/ProtectedRoute'
import { Roles } from '../auth/roles'
import ComingSoonPage from '../pages/common/ComingSoonPage'
import DashboardPage from '../pages/common/DashboardPage'
import TimetablePage from '../pages/common/TimetablePage'
import LoginPage from '../pages/auth/LoginPage'
import ForgotPasswordPage from '../pages/auth/ForgotPasswordPage'
import ResetPasswordPage from '../pages/auth/ResetPasswordPage'
import NotificationsPage from '../pages/notifications/NotificationsPage'
import PublicTimetablePage from '../pages/public/PublicTimetablePage'
import ProfilePage from '../pages/account/ProfilePage'
import CalendarExportPage from '../pages/account/CalendarExportPage'
import LecturerTimetablePage from '../pages/lecturer/LecturerTimetablePage'
import MyAvailabilityPage from '../pages/lecturer/MyAvailabilityPage'
import MyWorkloadPage from '../pages/lecturer/MyWorkloadPage'
import FreeSlotFinderPage from '../pages/planning/FreeSlotFinderPage'
import HallsPage from '../pages/halls/HallsPage'
import HallDetailsPage from '../pages/halls/HallDetailsPage'
import RelocationAssistantPage from '../pages/halls/RelocationAssistantPage'
import MaintenancePage from '../pages/halls/MaintenancePage'
import HallTimetablePage from '../pages/hallManager/HallTimetablePage'
import ReportsPage from '../pages/reports/ReportsPage'
import UtilisationReportPage from '../pages/reports/UtilisationReportPage'
import UsersPage from '../pages/admin/UsersPage'
import AcademicDataPage from '../pages/academic/AcademicDataPage'
import LecturersPage from '../pages/academic/LecturersPage'
import CalendarPage from '../pages/academic/CalendarPage'
import RolloverPage from '../pages/academic/RolloverPage'
import AllocationPage from '../pages/coordinator/AllocationPage'
import PlannerPage from '../pages/coordinator/PlannerPage'
import SessionChangesPage from '../pages/coordinator/SessionChangesPage'
import WorkloadBalancePage from '../pages/coordinator/WorkloadBalancePage'
import ProblemsPage from '../pages/coordinator/ProblemsPage'
import UnscheduledPage from '../pages/coordinator/UnscheduledPage'
import ClassRequestsPage from '../pages/requests/ClassRequestsPage'
import CaExamsPage from '../pages/exams/CaExamsPage'
import ExamDetailsPage from '../pages/exams/ExamDetailsPage'
import StudentChangesPage from '../pages/student/StudentChangesPage'
import StudentNotificationsPage from '../pages/student/StudentNotificationsPage'
import StudentTimetablePage from '../pages/student/StudentTimetablePage'

const adminPages = [
  { path: 'audit-log', title: 'Audit Log' },
]

export default function AppRoutes() {
  return (
    <Routes>
      <Route path="/" element={<Navigate to="/login" replace />} />
      <Route path="/login" element={<LoginPage />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      <Route path="/public/timetable" element={<PublicTimetablePage />} />

      <Route element={<ProtectedRoute />}>
        <Route element={<AppLayout />}>
          <Route path="/dashboard" element={<DashboardPage />} />
          <Route path="/timetable" element={<TimetablePage />} />
          <Route path="/account" element={<ProfilePage />} />
          <Route path="/notifications" element={<NotificationsPage />} />
          <Route path="/account/calendar" element={<CalendarExportPage />} />
          <Route path="/admin/reports" element={<Navigate to="/reports" replace />} />

          <Route
            path="/reports"
            element={<ProtectedRoute anyOf={[Roles.Coordinator, Roles.Admin]} />}
          >
            <Route index element={<ReportsPage />} />
            <Route path="utilisation" element={<UtilisationReportPage />} />
          </Route>

          <Route
            path="/free-slots"
            element={<ProtectedRoute anyOf={[Roles.Coordinator, Roles.Admin, Roles.Lecturer]} />}
          >
            <Route index element={<FreeSlotFinderPage />} />
          </Route>

          {/* CA exams: lecturers and coordinators schedule, admins look; hall managers open exams in their halls. */}
          <Route path="/exams" element={<ProtectedRoute anyOf={[Roles.Coordinator, Roles.Admin, Roles.Lecturer]} />}>
            <Route index element={<CaExamsPage />} />
          </Route>
          <Route
            path="/exams/:examId"
            element={<ProtectedRoute anyOf={[Roles.Coordinator, Roles.Admin, Roles.Lecturer, Roles.HallManager]} />}
          >
            <Route index element={<ExamDetailsPage />} />
          </Route>

          <Route path="/lecturer" element={<ProtectedRoute role={Roles.Lecturer} />}>
            <Route path="timetable" element={<LecturerTimetablePage />} />
            <Route path="availability" element={<MyAvailabilityPage />} />
            <Route path="workload" element={<MyWorkloadPage />} />
            <Route path="requests" element={<ClassRequestsPage />} />
          </Route>

          <Route path="/admin" element={<ProtectedRoute role={Roles.Admin} />}>
            <Route path="users" element={<UsersPage />} />
            {/* Halls & Buildings moved to /halls so the hall manager can open it too. */}
            <Route path="halls" element={<Navigate to="/halls" replace />} />
            <Route path="academic-data" element={<AcademicDataPage />} />
            <Route path="lecturers" element={<LecturersPage />} />
            <Route path="calendar" element={<CalendarPage />} />
            {adminPages.map((page) => (
              <Route
                key={page.path}
                path={page.path}
                element={<ComingSoonPage title={page.title} />}
              />
            ))}
          </Route>

          <Route path="/halls" element={<ProtectedRoute anyOf={[Roles.Admin, Roles.HallManager]} />}>
            <Route index element={<HallsPage />} />
            <Route path=":hallId" element={<HallDetailsPage />} />
          </Route>

          <Route path="/hall" element={<ProtectedRoute anyOf={[Roles.Admin, Roles.HallManager]} />}>
            <Route path="timetable" element={<HallTimetablePage />} />
            <Route path="maintenance" element={<MaintenancePage />} />
            <Route path="relocation" element={<RelocationAssistantPage />} />
          </Route>

          <Route
            path="/coordinator"
            element={<ProtectedRoute anyOf={[Roles.Coordinator, Roles.Admin]} />}
          >
            <Route path="timetable" element={<PlannerPage />} />
            <Route path="problems" element={<ProblemsPage />} />
            <Route path="unscheduled" element={<UnscheduledPage />} />
            <Route path="changes" element={<SessionChangesPage />} />
            <Route path="allocations" element={<AllocationPage />} />
            <Route path="workload" element={<WorkloadBalancePage />} />
            <Route path="rollover" element={<RolloverPage />} />
            <Route path="requests" element={<ClassRequestsPage />} />
          </Route>

          <Route path="/student" element={<ProtectedRoute anyOf={[Roles.Student, Roles.StudentRep]} />}>
            <Route path="requests" element={<ClassRequestsPage />} />
            <Route path="timetable" element={<StudentTimetablePage />} />
            <Route path="changes" element={<StudentChangesPage />} />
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
