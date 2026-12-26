import type { User } from '../services/authService'

// Must match the role names in backend/Timetable.Api/Data/DbSeeder.cs.
export const Roles = {
  Admin: 'Admin',
  Coordinator: 'Coordinator',
  Lecturer: 'Lecturer',
  HallManager: 'HallManager',
  StudentRep: 'StudentRep',
  Student: 'Student',
} as const

export type Role = (typeof Roles)[keyof typeof Roles]

const roleLabels: Record<Role, string> = {
  Admin: 'Administrator',
  Coordinator: 'Timetable Coordinator',
  Lecturer: 'Lecturer',
  HallManager: 'Hall Manager',
  StudentRep: 'Student Representative',
  Student: 'Student',
}

export function hasRole(user: User | null, role: Role) {
  return user?.roles.includes(role) ?? false
}

/** Staff roles in the order they are offered; the first is the one people start with. */
const staffRoles: Role[] = [Roles.Admin, Roles.Coordinator, Roles.Lecturer, Roles.HallManager]

/**
 * The roles a person can switch between with "View as". Someone with several staff roles sees
 * one role's menu and dashboard at a time. Student representatives need no switch: their menu is
 * the student menu plus their own page.
 */
export function viewsFor(roles: string[]): Role[] {
  const views = staffRoles.filter((r) => roles.includes(r))
  return views.length > 1 ? views : []
}

export const roleLabel = (role: Role) => roleLabels[role]

/** A readable name for the user's main role, e.g. "Administrator". */
export function primaryRoleLabel(user: User | null) {
  const role = (Object.values(Roles) as Role[]).find((r) => hasRole(user, r))
  return role ? roleLabels[role] : 'User'
}
