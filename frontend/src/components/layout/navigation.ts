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
  { label: 'Timetable Planner', to: '/coordinator/timetable', icon: 'calendar' },
  { label: 'Academic Data', to: '/admin/academic-data', icon: 'book' },
  { label: 'Lecturers', to: '/admin/lecturers', icon: 'users' },
  { label: 'Halls & Buildings', to: '/admin/halls', icon: 'hall' },
  { label: 'Academic Calendar', to: '/admin/calendar', icon: 'calendar' },
  { label: 'Reports', to: '/admin/reports', icon: 'report' },
  { label: 'Audit Log', to: '/admin/audit-log', icon: 'request' },
]

/** The timetable coordinator plans sessions and fixes problems. */
export const coordinatorNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'Timetable Planner', to: '/coordinator/timetable', icon: 'calendar' },
  { label: 'Problems & Fixes', to: '/coordinator/problems', icon: 'request' },
  { label: 'Unscheduled Subjects', to: '/coordinator/unscheduled', icon: 'book' },
]

/** Students only see their own pages: no admin or staff pages. */
export const studentNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'My Timetable', to: '/student/timetable', icon: 'calendar' },
  { label: 'Notifications', to: '/student/notifications', icon: 'bell' },
]

const defaultNavItems: NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: 'dashboard' },
  { label: 'Timetable', to: '/timetable', icon: 'calendar' },
]

export function navItemsFor(user: User | null): NavItem[] {
  if (hasRole(user, Roles.Admin)) return adminNavItems
  if (hasRole(user, Roles.Coordinator)) return coordinatorNavItems
  if (hasRole(user, Roles.Student)) return studentNavItems
  return defaultNavItems
}
