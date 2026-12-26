import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession, testUser } from '../../test/helpers'

function setup(roles: string[]) {
  const user = { ...testUser, roles }
  storeSession({ ...makeSession(), user })
  return mockFetch((url) => {
    if (url === '/api/auth/me') return jsonResponse(user)
    if (/dashboard|profile/.test(url)) return jsonResponse({}, 404)
    return jsonResponse({ items: [], page: 1, pageSize: 25, total: 0 })
  })
}

const menu = () => within(screen.getByRole('navigation', { name: 'Main navigation' }))

describe('View as', () => {
  afterEach(() => localStorage.clear())

  it('switches the menu between a person\'s staff roles and remembers it', async () => {
    setup(['Admin', 'Lecturer'])
    const user = userEvent.setup()
    const { unmount } = renderApp('/account')
    expect(menu().getByRole('link', { name: 'Users & Access' })).toBeInTheDocument()

    await user.selectOptions(screen.getByLabelText('View as'), 'Lecturer')
    expect(menu().getByRole('link', { name: 'My Timetable' })).toBeInTheDocument()
    expect(menu().queryByRole('link', { name: 'Users & Access' })).not.toBeInTheDocument()

    unmount()
    renderApp('/account')
    expect(screen.getByLabelText('View as')).toHaveValue('Lecturer')
  })

  it('still opens a page of the other role from a link', async () => {
    localStorage.setItem('timetable.viewAs', 'Lecturer')
    setup(['Admin', 'Lecturer'])
    renderApp('/admin/audit-log')

    expect(await screen.findByRole('heading', { name: 'Audit Log' })).toBeInTheDocument()
  })

  it('shows a coordinator who teaches only their own requests in the lecturer view', async () => {
    localStorage.setItem('timetable.viewAs', 'Lecturer')
    const fetchMock = setup(['Coordinator', 'Lecturer'])
    renderApp('/lecturer/requests')

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([u]) => /class-requests\?.*mine=true/.test(String(u)))).toBe(true),
    )
  })

  it.each([[['Admin']], [['Student', 'StudentRep']]])('is not shown for %j', (roles) => {
    localStorage.setItem('timetable.viewAs', 'Lecturer')
    setup(roles)
    renderApp('/account')

    expect(screen.queryByLabelText('View as')).not.toBeInTheDocument()
  })
})
