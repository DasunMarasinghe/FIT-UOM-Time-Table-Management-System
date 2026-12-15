import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import {
  jsonResponse,
  makeSession,
  mockFetch,
  renderApp,
  storeSession,
  testUser,
} from '../../test/helpers'
import type { User } from '../../services/authService'
import { adminNavItems } from '../../components/layout/navigation'
import type { AdminDashboard } from '../../services/meService'
import { setupAreas, statCards } from './adminDashboardData'

const figures: AdminDashboard = {
  userAccounts: 41, subjects: 17, batches: 5, halls: 12, roles: 6, degreeProgrammes: 2, lecturers: 9,
  activeSemester: { id: 'sem-1', name: '2026/2027 Semester 1' }, availableHalls: 11, hallsUnderMaintenance: 1,
}

function signInAs(user: User) {
  storeSession({ ...makeSession(), user })
  mockFetch((url) => jsonResponse(url.includes('/api/v1/dashboard/admin') ? figures : user))
}

const lecturer: User = {
  ...testUser,
  id: 'user-2',
  email: 'lecturer@uom.example',
  fullName: 'A Lecturer',
  roles: ['Lecturer'],
}

describe('Administrator dashboard', () => {
  it('shows the admin dashboard to an admin', () => {
    signInAs(testUser)
    renderApp('/dashboard')

    expect(
      screen.getByRole('heading', { name: 'Administrator Dashboard' }),
    ).toBeInTheDocument()
    expect(
      screen.getByText('Manage academic setup, access and system records'),
    ).toBeInTheDocument()
  })

  it('shows every summary card', async () => {
    signInAs(testUser)
    renderApp('/dashboard')

    const summary = screen.getByRole('region', { name: 'Summary' })

    expect(await within(summary).findByText('41')).toBeInTheDocument()
    for (const card of statCards(figures)) {
      expect(within(summary).getByText(card.label)).toBeInTheDocument()
      expect(within(summary).getByText(String(card.value))).toBeInTheDocument()
    }
  })

  it('shows the live status of each area', async () => {
    signInAs(testUser)
    renderApp('/dashboard')

    const table = screen.getByRole('table')
    expect(await within(table).findByText('11 available · 1 maintenance')).toBeInTheDocument()
    expect(within(table).getByText('17 subjects · 2 programmes')).toBeInTheDocument()
    expect(within(table).getByText('2026/2027 Semester 1 active')).toBeInTheDocument()
  })

  it('lists each setup area with a working link', () => {
    signInAs(testUser)
    renderApp('/dashboard')

    const table = screen.getByRole('table')
    const rows = within(table).getAllByRole('row')

    // One heading row plus one row per area.
    expect(rows).toHaveLength(setupAreas(figures).length + 1)

    for (const area of setupAreas(figures)) {
      const link = within(table).getByRole('link', { name: area.actionLabel })
      expect(link).toHaveAttribute('href', area.actionTo)
    }
  })

  it('shows the admin navigation with Dashboard marked as current', () => {
    signInAs(testUser)
    renderApp('/dashboard')

    const nav = screen.getByRole('navigation', { name: 'Main navigation' })

    for (const item of adminNavItems) {
      expect(within(nav).getByRole('link', { name: item.label })).toHaveAttribute(
        'href',
        item.to,
      )
    }

    expect(within(nav).getByRole('link', { name: 'Dashboard' })).toHaveAttribute(
      'aria-current',
      'page',
    )
  })

  it('opens an admin page from the overview table', async () => {
    signInAs(testUser)
    const user = userEvent.setup()
    renderApp('/dashboard')

    await user.click(screen.getByRole('link', { name: 'Manage halls' }))

    expect(
      screen.getByRole('heading', { name: 'Halls & Buildings' }),
    ).toBeInTheDocument()
  })
})

describe('non-admin users', () => {
  it('see their own dashboard, not the admin one', () => {
    signInAs(lecturer)
    renderApp('/dashboard')

    expect(screen.getByRole('heading', { name: 'Lecturer Dashboard' })).toBeInTheDocument()
    expect(screen.queryByText('Academic setup overview')).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Users & Access' })).not.toBeInTheDocument()
  })

  it('are sent back to the dashboard from admin pages', () => {
    signInAs(lecturer)
    renderApp('/admin/users')

    expect(screen.getByRole('heading', { name: 'Lecturer Dashboard' })).toBeInTheDocument()
    expect(
      screen.queryByRole('heading', { name: 'Users & Access' }),
    ).not.toBeInTheDocument()
  })
})
