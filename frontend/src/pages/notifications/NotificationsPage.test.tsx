import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'

const lecturer: User = { id: 'lect-1', email: 'l@uom.example', fullName: 'Kasun', roles: ['Lecturer'] }

function setup() {
  storeSession({ ...makeSession(), user: lecturer })
  let read = false
  return mockFetch(async (url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    if (pathname === '/api/auth/me') return jsonResponse(lecturer)
    if (pathname === '/api/v1/notifications/n1/read' && init?.method === 'POST') {
      read = true
      return new Response(null, { status: 204 })
    }
    if (pathname === '/api/v1/notifications') {
      return jsonResponse({
        items: [{
          id: 'n1', type: 'REQUEST_DECISION', title: 'Request approved', body: 'IN2101 extra class',
          link: '/requests/r1', createdAt: '2026-12-10T08:00:00Z', readAt: read ? '2026-12-11T08:00:00Z' : null,
        }],
        total: 1,
      })
    }
    return jsonResponse({}, 404)
  })
}

describe('Notifications page', () => {
  it('links a request to the lecturer requests page and marks it as read', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/notifications')

    expect(await screen.findByRole('link', { name: 'Open Request approved' })).toHaveAttribute('href', '/lecturer/requests')
    await user.click(screen.getByRole('button', { name: 'Mark Request approved as read' }))

    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Mark Request approved as read' })).not.toBeInTheDocument(),
    )
    expect(fetchMock.mock.calls.some(([u]) => String(u) === '/api/v1/notifications/n1/read')).toBe(true)
  })
})
