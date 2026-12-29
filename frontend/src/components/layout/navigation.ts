import { Roles, hasRole } from '../../auth/roles'
import type { User } from '../../services/authService'

export interface NavItem {
  label: string
  to: string
  /** File name in public/images/icons, without ".svg". */
  icon: string
}

export const adminNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'Users & Access', to: '/admin/users', icon: 'users' },
  { label: 'Semester Timetable Builder', to: '/coordinator/timetable', icon: 'calendar' },
  { label: 'Class Requests', to: '/coordinator/requests', icon: 'request' },
  { label: 'CA Exams', to: '/exams', icon: 'book' },
  { label: 'Session Changes', to: '/coordinator/changes', icon: 'request' },
  { label: 'Lecturer Allocation', to: '/coordinator/allocations', icon: 'users' },
  { label: 'Workload Balance', to: '/coordinator/workload', icon: 'report' },
  { label: 'Academic Data', to: '/admin/academic-data', icon: 'book' },
  { label: 'Lecturers', to: '/admin/lecturers', icon: 'users' },
  { label: 'Halls & Buildings', to: '/halls', icon: 'hall' },
  { label: 'Academic Calendar', to: '/admin/calendar', icon: 'calendar' },
  { label: 'Free Slot Finder', to: '/free-slots', icon: 'hall' },
  { label: 'Reports', to: '/reports', icon: 'report' },
  { label: 'Notifications', to: '/notifications', icon: 'bell' },
  { label: 'Security', to: '/admin/security', icon: 'users' },
  { label: 'Audit Log', to: '/admin/audit-log', icon: 'request' },
]

/** The timetable coordinator plans sessions and fixes problems. */
export const coordinatorNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'Semester Timetable Builder', to: '/coordinator/timetable', icon: 'calendar' },
  { label: 'Class Requests', to: '/coordinator/requests', icon: 'request' },
  { label: 'CA Exams', to: '/exams', icon: 'book' },
  { label: 'Session Changes', to: '/coordinator/changes', icon: 'request' },
  { label: 'Clash Resolution', to: '/coordinator/problems', icon: 'request' },
  { label: 'Unallocated Sessions', to: '/coordinator/unscheduled', icon: 'book' },
  { label: 'Lecturer Allocation', to: '/coordinator/allocations', icon: 'users' },
  { label: 'Workload Balance', to: '/coordinator/workload', icon: 'report' },
  { label: 'Semester Rollover', to: '/coordinator/rollover', icon: 'calendar' },
  { label: 'Free Slot Finder', to: '/free-slots', icon: 'hall' },
  { label: 'Reports', to: '/reports', icon: 'report' },
  { label: 'Notifications', to: '/notifications', icon: 'bell' },
]

/** The hall manager looks after halls, their timetables and closures. */
export const hallManagerNavItems: NavItem[] = [
  { label: 'Hall Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'Halls & Buildings', to: '/halls', icon: 'hall' },
  { label: 'Hall Timetable', to: '/hall/timetable', icon: 'hall' },
  { label: 'Maintenance', to: '/hall/maintenance', icon: 'hall' },
  { label: 'Relocation Assistant', to: '/hall/relocation', icon: 'hall' },
]

/** Lecturers see their own classes and can look for free times. */
export const lecturerNavItems: NavItem[] = [
  { label: 'My Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'My Timetable', to: '/lecturer/timetable', icon: 'calendar' },
  { label: 'My Availability', to: '/lecturer/availability', icon: 'calendar' },
  { label: 'My Workload', to: '/lecturer/workload', icon: 'report' },
  { label: 'My Requests', to: '/lecturer/requests', icon: 'request' },
  { label: 'CA Exams', to: '/exams', icon: 'book' },
  { label: 'Free Slot Finder', to: '/free-slots', icon: 'hall' },
  { label: 'Notifications', to: '/notifications', icon: 'bell' },
  { label: 'Calendar Export', to: '/account/calendar', icon: 'book' },
]

/** Students only see their own pages: no admin or staff pages. */
export const studentNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'My Timetable', to: '/student/timetable', icon: 'calendar' },
  { label: 'Session Changes', to: '/student/changes', icon: 'request' },
  { label: 'Notifications', to: '/student/notifications', icon: 'bell' },
  { label: 'Calendar Export', to: '/account/calendar', icon: 'book' },
]

const defaultNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'Timetable', to: '/timetable', icon: 'calendar' },
  { label: 'Notifications', to: '/notifications', icon: 'bell' },
]

export function navItemsFor(user: User | null): NavItem[] {
  if (hasRole(user, Roles.Admin)) return adminNavItems
  if (hasRole(user, Roles.Coordinator)) return coordinatorNavItems
  if (hasRole(user, Roles.HallManager)) return hallManagerNavItems
  if (hasRole(user, Roles.StudentRep)) {
    const requests: NavItem = { label: 'Revision Requests', to: '/student/requests', icon: 'request' }
    return [...studentNavItems.slice(0, 2), requests, ...studentNavItems.slice(2)]
  }
  if (hasRole(user, Roles.Student)) return studentNavItems
  if (hasRole(user, Roles.Lecturer)) return lecturerNavItems
  return defaultNavItems
}
