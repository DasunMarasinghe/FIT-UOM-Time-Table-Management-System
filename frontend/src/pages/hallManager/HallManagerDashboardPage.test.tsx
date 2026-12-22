import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'

// Screen 22: the hall manager dashboard.

const manager: User = { id: 'hm-1', email: 'halls@uom.example', fullName: 'Hall Manager', roles: ['HallManager'] }

describe('Hall manager dashboard', () => {
  it('shows the halls and moves the affected classes', async () => {
    storeSession({ ...makeSession(), user: manager })
    const fetchMock = mockFetch(async (url, init) => {
      const { pathname } = new URL(url, 'http://localhost')
      if (pathname === '/api/v1/dashboard/hall') {
        return jsonResponse({
          managedHalls: 1, availableHalls: 0, underMaintenance: 1, todaysBookings: 3,
          halls: [{ hallId: 'h1', name: 'Lab 1', buildingName: 'IT Building', capacity: 60, hallType: 'COMPUTER_LAB', equipment: ['Projector'], status: 'MAINTENANCE', maintenanceUntil: '2026-12-20T10:00:00Z' }],
          displacedSessions: [{ maintenanceId: 'm1', hallId: 'h1', hallName: 'Lab 1', startsAt: '2026-12-15T02:00:00Z', endsAt: '2026-12-20T10:00:00Z', reason: 'Rewiring', classesAffected: 1 }],
          upcomingExams: [],
        })
      }
      if (pathname === '/api/v1/maintenance/m1/relocation-plan') {
        return jsonResponse({
          placedCount: 1, unplacedCount: 0,
          moves: [{ class: { occurrenceId: 'o1', date: '2026-12-16', startTime: '08:15:00', endTime: '10:15:00', subjectCode: 'IN2101', batchName: 'IT 2024 Batch' }, newHall: { hallName: 'Lab 2', capacity: 70 }, note: null }],
        })
      }
      if (pathname === '/api/v1/maintenance/m1/relocate-classes' && init?.method === 'POST') {
        return jsonResponse({ moved: 1, notPlaced: 0, failed: 0 })
      }
      return jsonResponse(manager)
    })
    const user = userEvent.setup()
    renderApp('/dashboard')

    const table = await screen.findByRole('table', { name: 'My halls' })
    expect(within(table).getByText(/Maintenance until/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Review move for Lab 1' }))
    const dialog = screen.getByRole('dialog', { name: 'Move classes — Lab 1' })
    expect(await within(dialog).findByText('→ Lab 2')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Move classes' }))

    expect(await screen.findByText('Moved 1 class out of Lab 1.')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([u]) => String(u).endsWith('/relocate-classes'))).toBe(true)
  })
})

describe('Hall manager dashboard: CA exams', () => {
  const dashboard = {
    managedHalls: 2, availableHalls: 2, underMaintenance: 0, todaysBookings: 0,
    halls: [], displacedSessions: [],
  }

  it('lists the exams in the manager’s halls with the index range of each room and links to the week', async () => {
    storeSession({ ...makeSession(), user: manager })
    mockFetch(async (url) => {
      const { pathname } = new URL(url, 'http://localhost')
      if (pathname === '/api/v1/dashboard/hall') {
        return jsonResponse({
          ...dashboard,
          upcomingExams: [
            {
              examId: 'e1', subjectCode: 'IN2101', subjectName: 'Object Oriented Programming',
              batchName: 'IT 2024 Batch',
              // Tue 03 Nov 2026, 10:00-11:30 in Sri Lanka (04:30-06:00 UTC).
              startsAt: '2026-11-03T04:30:00Z', endsAt: '2026-11-03T06:00:00Z',
              rooms: [
                { hallId: 'h2', hallName: 'Lab 02', firstIndex: '244061L', lastIndex: '244120D', studentCount: 60 },
                { hallId: 'h3', hallName: 'Lab 03', firstIndex: '244121E', lastIndex: '244150H', studentCount: 30 },
              ],
            },
          ],
        })
      }
      return jsonResponse(manager)
    })
    renderApp('/dashboard')

    const card = await screen.findByRole('region', { name: 'Upcoming CA exams' })
    expect(within(card).getByText('IN2101 · IT 2024 Batch')).toBeInTheDocument()
    expect(card).toHaveTextContent('10:00–11:30')
    expect(card).toHaveTextContent('Lab 02: 244061L–244120D (60 students)')
    expect(card).toHaveTextContent('Lab 03: 244121E–244150H (30 students)')
    // The Monday of that week, so the timetable opens on the right week.
    expect(within(card).getByRole('link', { name: 'View IN2101 exam on the timetable' }))
      .toHaveAttribute('href', '/hall/timetable?week=2026-11-02')
  })

  it('says so when no exam is booked', async () => {
    storeSession({ ...makeSession(), user: manager })
    mockFetch(async (url) => {
      const { pathname } = new URL(url, 'http://localhost')
      return pathname === '/api/v1/dashboard/hall'
        ? jsonResponse({ ...dashboard, upcomingExams: [] })
        : jsonResponse(manager)
    })
    renderApp('/dashboard')

    expect(await screen.findByText('No CA exam is booked in your halls.')).toBeInTheDocument()
  })
})
