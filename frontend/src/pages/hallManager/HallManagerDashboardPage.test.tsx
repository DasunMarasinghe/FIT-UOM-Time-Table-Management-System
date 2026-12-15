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
