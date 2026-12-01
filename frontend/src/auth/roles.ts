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

/** A readable name for the user's main role, e.g. "Administrator". */
export function primaryRoleLabel(user: User | null) {
  const role = (Object.values(Roles) as Role[]).find((r) => hasRole(user, r))
  return role ? roleLabels[role] : 'User'
}
