// Sample figures from the Figma design. Replace with API data once the
// backend has endpoints for users, subjects, batches and halls.

export interface StatCard {
  label: string
  value: number
}

export interface SetupArea {
  area: string
  status: string
  actionLabel: string
  actionTo: string
}

export const statCards: StatCard[] = [
  { label: 'User accounts', value: 126 },
  { label: 'Subjects', value: 24 },
  { label: 'Batches', value: 6 },
  { label: 'Halls', value: 16 },
]

export const setupAreas: SetupArea[] = [
  {
    area: 'User accounts and roles',
    status: 'Six role types configured',
    actionLabel: 'Manage users',
    actionTo: '/admin/users',
  },
  {
    area: 'Subjects and degree programmes',
    status: '24 subjects · 2 programmes',
    actionLabel: 'Manage academic data',
    actionTo: '/admin/academic-data',
  },
  {
    area: 'Lecturer profiles',
    status: '32 active lecturers',
    actionLabel: 'Manage lecturers',
    actionTo: '/admin/lecturers',
  },
  {
    area: 'Academic calendar',
    status: 'Semester 1 active',
    actionLabel: 'Manage calendar',
    actionTo: '/admin/calendar',
  },
  {
    area: 'Halls and buildings',
    status: '15 available · 1 maintenance',
    actionLabel: 'Manage halls',
    actionTo: '/admin/halls',
  },
]

export const recentActivity =
  'Academic calendar updated · Lecturer profile edited · User role changed. ' +
  'All important changes are recorded in the audit log.'

export const dataNote =
  'Illustrative sample data · Academic year 2026/2027 · Semester 1'
