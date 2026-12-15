// What the administrator dashboard shows, built from GET /api/v1/dashboard/admin.
import type { AdminDashboard } from '../../services/meService'

export interface StatCard {
  label: string
  /** null while loading. */
  value: number | null
}

export interface SetupArea {
  area: string
  status: string
  actionLabel: string
  actionTo: string
}

export function statCards(data: AdminDashboard | null): StatCard[] {
  return [
    { label: 'User accounts', value: data?.userAccounts ?? null },
    { label: 'Subjects', value: data?.subjects ?? null },
    { label: 'Batches', value: data?.batches ?? null },
    { label: 'Halls', value: data?.halls ?? null },
  ]
}

const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`

/** The links are always shown; the statuses read "…" until the figures arrive. */
export function setupAreas(data: AdminDashboard | null): SetupArea[] {
  const status = (text: (d: AdminDashboard) => string) => (data ? text(data) : '…')
  return [
    {
      area: 'User accounts and roles',
      status: status((d) => `${count(d.roles, 'role type')} configured`),
      actionLabel: 'Manage users',
      actionTo: '/admin/users',
    },
    {
      area: 'Subjects and degree programmes',
      status: status((d) => `${count(d.subjects, 'subject')} · ${count(d.degreeProgrammes, 'programme')}`),
      actionLabel: 'Manage academic data',
      actionTo: '/admin/academic-data',
    },
    {
      area: 'Lecturer profiles',
      status: status((d) => count(d.lecturers, 'lecturer')),
      actionLabel: 'Manage lecturers',
      actionTo: '/admin/lecturers',
    },
    {
      area: 'Academic calendar',
      status: status((d) => (d.activeSemester ? `${d.activeSemester.name} active` : 'No active semester')),
      actionLabel: 'Manage calendar',
      actionTo: '/admin/calendar',
    },
    {
      area: 'Halls and buildings',
      status: status((d) => `${d.availableHalls} available · ${d.hallsUnderMaintenance} maintenance`),
      actionLabel: 'Manage halls',
      actionTo: '/admin/halls',
    },
  ]
}
