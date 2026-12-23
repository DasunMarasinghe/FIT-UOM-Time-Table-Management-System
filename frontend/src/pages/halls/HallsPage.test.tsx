import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession, testUser } from '../../test/helpers'
import type { User } from '../../services/authService'

// Screen 15: Halls & Buildings.

const manager: User = { id: 'hm-1', email: 'halls@uom.example', fullName: 'Hall Manager', roles: ['HallManager'] }

const halls = [
  { hallId: 'h1', name: 'Hall 01', buildingId: 'b1', buildingName: 'Building A', capacity: 150, hallType: 'LECTURE_HALL', equipment: ['Projector'], status: 'AVAILABLE', maintenanceUntil: null },
  { hallId: 'h2', name: 'Computer Lab 01', buildingId: 'b2', buildingName: 'Building B', capacity: 80, hallType: 'COMPUTER_LAB', equipment: ['PCs', 'Projector'], status: 'AVAILABLE', maintenanceUntil: null },
  { hallId: 'h3', name: 'Hall 03', buildingId: 'b2', buildingName: 'Building B', capacity: 180, hallType: 'LECTURE_HALL', equipment: ['Projector'], status: 'MAINTENANCE', maintenanceUntil: '2026-12-30T10:00:00Z' },
]

const paged = (items: unknown[]) => jsonResponse({ items, total: items.length })

/** Answers every call the screen makes, and remembers the ones that change something. */
function mockHalls(user: User = testUser) {
  const writes: { method: string; path: string; body: unknown }[] = []
  const fetchMock = mockFetch(async (url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      writes.push({ method, path: pathname, body: init?.body ? JSON.parse(String(init.body)) : null })
      if (method === 'DELETE') return new Response(null, { status: 204 })
      if (pathname === '/api/v1/halls') return jsonResponse({ id: 'new', name: 'Lecture Hall 09' }, 201)
      if (pathname === '/api/v1/halls/h1') return jsonResponse({ id: 'h1', name: 'Hall 01' })
      return jsonResponse({}, 201)
    }
    switch (pathname) {
      case '/api/v1/dashboard/hall':
        return jsonResponse({
          managedHalls: 3, availableHalls: 2, underMaintenance: 1, todaysBookings: 0, halls, displacedSessions: [], upcomingExams: [],
        })
      case '/api/v1/buildings':
        return paged([
          { id: 'b1', name: 'Building A', location: null, managerId: 'hm-1', managerName: 'Hall Manager', hallCount: 1 },
          { id: 'b2', name: 'Building B', location: 'Katubedda', managerId: 'someone-else', managerName: 'Someone Else', hallCount: 2 },
        ])
      case '/api/v1/users':
        return paged([
          { id: 'hm-1', email: 'halls@uom.example', fullName: 'Hall Manager', roles: ['HallManager'], batchId: null, batchName: null },
          { id: 'hm-2', email: 'second@uom.example', fullName: 'Second Manager', roles: ['HallManager'], batchId: null, batchName: null },
        ])
      case '/api/v1/equipment':
        return paged([{ id: 'e1', name: 'Projector' }, { id: 'e2', name: 'PCs' }])
      case '/api/v1/halls/h1/equipment':
        return jsonResponse([{ id: 'r1', hallId: 'h1', equipmentId: 'e1', equipmentName: 'Projector', quantity: 1, condition: 'WORKING' }])
      case '/api/v1/maintenance':
        return paged([{ id: 'm1', hallId: 'h3', hallName: 'Hall 03', startsAt: '2026-12-20T02:00:00Z', endsAt: '2026-12-30T10:00:00Z', reason: 'Projector maintenance' }])
      default:
        return jsonResponse(user)
    }
  })
  return { fetchMock, writes }
}

function signIn(user: User) {
  storeSession({ ...makeSession(), user })
}

const rowNames = (table: HTMLElement) =>
  within(table).getAllByRole('row').slice(1).map((r) => within(r).getAllByRole('cell')[0].textContent)

describe('Halls & Buildings', () => {
  it('lists the halls with their status, and filters and sorts them', async () => {
    signIn(testUser)
    mockHalls()
    const user = userEvent.setup()
    renderApp('/halls')

    const table = await screen.findByRole('table', { name: 'Halls' })
    expect(rowNames(table)).toEqual(['Computer Lab 01 · Building B', 'Hall 01 · Building A', 'Hall 03 · Building B'])
    expect(within(table).getByText('Lab · PCs / Projector')).toBeInTheDocument()
    expect(within(table).getAllByText('Lecture · Projector')).toHaveLength(2)
    expect(within(table).getAllByText('Available')).toHaveLength(2)
    expect(within(table).getByText('Maintenance')).toBeInTheDocument()

    const summary = screen.getByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Total halls').previousSibling).toHaveTextContent('3')
    expect(within(summary).getByText('Under maintenance').previousSibling).toHaveTextContent('1')

    await user.selectOptions(screen.getByLabelText('Hall type'), 'COMPUTER_LAB')
    expect(rowNames(screen.getByRole('table', { name: 'Halls' }))).toEqual(['Computer Lab 01 · Building B'])

    await user.selectOptions(screen.getByLabelText('Hall type'), '')
    await user.selectOptions(screen.getByLabelText('Status'), 'MAINTENANCE')
    expect(rowNames(screen.getByRole('table', { name: 'Halls' }))).toEqual(['Hall 03 · Building B'])

    await user.selectOptions(screen.getByLabelText('Status'), '')
    await user.selectOptions(screen.getByLabelText('Building'), 'b1')
    expect(rowNames(screen.getByRole('table', { name: 'Halls' }))).toEqual(['Hall 01 · Building A'])

    await user.selectOptions(screen.getByLabelText('Building'), '')
    await user.click(screen.getByRole('button', { name: 'Capacity' }))
    expect(rowNames(screen.getByRole('table', { name: 'Halls' }))[0]).toBe('Computer Lab 01 · Building B')
    await user.click(screen.getByRole('button', { name: /Capacity/ }))
    expect(rowNames(screen.getByRole('table', { name: 'Halls' }))[0]).toBe('Hall 03 · Building B')
  })

  it('adds a hall and its equipment', async () => {
    signIn(testUser)
    const { writes } = mockHalls()
    const user = userEvent.setup()
    renderApp('/halls')

    await user.click(await screen.findByRole('button', { name: '+ Add Hall' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage hall' })

    // Nothing is sent while the form is incomplete.
    await user.click(within(dialog).getByRole('button', { name: 'Save hall' }))
    expect(within(dialog).getByText('Enter the hall name.')).toBeInTheDocument()
    expect(within(dialog).getByText('Choose a building.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter whole seats from 1 to 1000.')).toBeInTheDocument()
    expect(writes).toHaveLength(0)

    await user.type(within(dialog).getByLabelText('Hall'), 'Lecture Hall 09')
    await user.selectOptions(within(dialog).getByLabelText('Building'), 'Building A')
    await user.type(within(dialog).getByLabelText('Capacity'), '90')
    await user.click(await within(dialog).findByRole('checkbox', { name: 'Projector' }))
    await user.click(within(dialog).getByRole('button', { name: 'Save hall' }))

    expect(await screen.findByText('Added Lecture Hall 09.')).toBeInTheDocument()
    expect(writes).toEqual([
      { method: 'POST', path: '/api/v1/halls', body: { name: 'Lecture Hall 09', buildingId: 'b1', capacity: 90, hallType: 'LECTURE_HALL' } },
      { method: 'POST', path: '/api/v1/halls/new/equipment', body: { equipmentId: 'e1', quantity: 1, condition: 'WORKING' } },
    ])
  })

  it('edits a hall and brings its equipment in line', async () => {
    signIn(testUser)
    const { writes } = mockHalls()
    const user = userEvent.setup()
    renderApp('/halls')

    await user.click(await screen.findByRole('button', { name: 'View details for Hall 01' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage hall' })
    expect(within(dialog).getByLabelText('Hall')).toHaveValue('Hall 01')
    expect(within(dialog).getByLabelText('Capacity')).toHaveValue(150)
    expect(within(dialog).getByRole('link', { name: 'Equipment and availability' })).toHaveAttribute('href', '/halls/h1')

    const projector = await within(dialog).findByRole('checkbox', { name: 'Projector' })
    await waitForChecked(projector)
    await user.click(projector) // remove
    await user.click(within(dialog).getByRole('checkbox', { name: 'PCs' })) // add
    await user.clear(within(dialog).getByLabelText('Capacity'))
    await user.type(within(dialog).getByLabelText('Capacity'), '160')
    await user.click(within(dialog).getByRole('button', { name: 'Save hall' }))

    expect(await screen.findByText('Updated Hall 01.')).toBeInTheDocument()
    expect(writes).toEqual([
      { method: 'PUT', path: '/api/v1/halls/h1', body: { name: 'Hall 01', buildingId: 'b1', capacity: 160, hallType: 'LECTURE_HALL' } },
      { method: 'POST', path: '/api/v1/halls/h1/equipment', body: { equipmentId: 'e2', quantity: 1, condition: 'WORKING' } },
      { method: 'DELETE', path: '/api/v1/halls/h1/equipment/r1', body: null },
    ])
  })

  it('offers a hall manager only the buildings they manage, and an administrator all of them', async () => {
    signIn(manager)
    mockHalls(manager)
    const user = userEvent.setup()
    const { unmount } = renderApp('/halls')

    await user.click(await screen.findByRole('button', { name: '+ Add Hall' }))
    let dialog = screen.getByRole('dialog', { name: 'Manage hall' })
    const options = (d: HTMLElement) => within(within(d).getByLabelText('Building')).getAllByRole('option').map((o) => o.textContent)
    expect(options(dialog)).toEqual(['Choose a building', 'Building A'])
    unmount()
    localStorage.clear()

    signIn(testUser)
    mockHalls(testUser)
    renderApp('/halls')
    await user.click(await screen.findByRole('button', { name: '+ Add Hall' }))
    dialog = screen.getByRole('dialog', { name: 'Manage hall' })
    expect(options(dialog)).toEqual(['Choose a building', 'Building A', 'Building B'])
  })

  it('tells a hall manager who manages no building what to do', async () => {
    signIn({ ...manager, id: 'nobody' })
    mockHalls({ ...manager, id: 'nobody' })
    const user = userEvent.setup()
    renderApp('/halls')

    await user.click(await screen.findByRole('button', { name: '+ Add Hall' }))
    expect(within(screen.getByRole('dialog', { name: 'Manage hall' })).getByText(/You do not manage any building yet/)).toBeInTheDocument()
  })

  it('lets an administrator add a building and choose its hall manager', async () => {
    signIn(testUser)
    const { writes } = mockHalls()
    const user = userEvent.setup()
    renderApp('/halls')

    const table = await screen.findByRole('table', { name: 'Buildings' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows[0]).toHaveTextContent('Building A')
    expect(rows[0]).toHaveTextContent('Hall Manager')
    expect(rows[1]).toHaveTextContent('Katubedda')
    expect(rows[1]).toHaveTextContent('Someone Else')

    await user.click(screen.getByRole('button', { name: '+ Add building' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage building' })
    await user.click(within(dialog).getByRole('button', { name: 'Save building' }))
    expect(within(dialog).getByText('Enter the building name.')).toBeInTheDocument()
    expect(writes).toHaveLength(0)

    await user.type(within(dialog).getByLabelText('Building'), 'Building C')
    await user.type(within(dialog).getByLabelText('Location (optional)'), 'Katubedda')
    await within(dialog).findByRole('option', { name: 'Second Manager · second@uom.example' })
    await user.selectOptions(within(dialog).getByLabelText('Hall manager'), 'hm-2')
    await user.click(within(dialog).getByRole('button', { name: 'Save building' }))

    expect(await screen.findByText('Added Building C.')).toBeInTheDocument()
    expect(writes).toEqual([
      { method: 'POST', path: '/api/v1/buildings', body: { name: 'Building C', location: 'Katubedda', managerId: 'hm-2' } },
    ])
  })

  it('changes who manages a building', async () => {
    signIn(testUser)
    const { writes } = mockHalls()
    const user = userEvent.setup()
    renderApp('/halls')

    await user.click(await screen.findByRole('button', { name: 'Edit Building B' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage building' })
    expect(within(dialog).getByLabelText('Building')).toHaveValue('Building B')

    const manager = await within(dialog).findByLabelText('Hall manager')
    await within(dialog).findByRole('option', { name: 'Second Manager · second@uom.example' })
    // The current manager has no Hall Manager role in the list, but stays chosen until changed.
    expect(manager).toHaveValue('someone-else')
    expect(within(manager).getByRole('option', { name: 'Someone Else (current)' })).toBeInTheDocument()

    await user.selectOptions(manager, 'hm-1')
    await user.click(within(dialog).getByRole('button', { name: 'Save building' }))

    expect(await screen.findByText('Updated Building B.')).toBeInTheDocument()
    expect(writes).toEqual([
      { method: 'PUT', path: '/api/v1/buildings/b2', body: { name: 'Building B', location: 'Katubedda', managerId: 'hm-1' } },
    ])
  })

  it('does not show the buildings card to a hall manager', async () => {
    signIn(manager)
    mockHalls(manager)
    renderApp('/halls')

    expect(await screen.findByRole('table', { name: 'Halls' })).toBeInTheDocument()
    expect(screen.queryByRole('table', { name: 'Buildings' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: '+ Add building' })).not.toBeInTheDocument()
  })

  it('shows why a hall is closed', async () => {
    signIn(testUser)
    mockHalls()
    const user = userEvent.setup()
    renderApp('/halls')

    await user.click(await screen.findByRole('button', { name: 'View maintenance for Hall 03' }))
    const dialog = screen.getByRole('dialog', { name: 'Hall maintenance overview' })
    expect(await within(dialog).findByText('Hall 03 · Projector maintenance')).toBeInTheDocument()
    expect(within(dialog).getByText(/Unavailable during the recorded maintenance window/)).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('dialog', { name: 'Hall maintenance overview' })).not.toBeInTheDocument()
  })

  it('opens from the hall manager menu and the old administrator address', async () => {
    signIn(manager)
    mockHalls(manager)
    const user = userEvent.setup()
    renderApp('/dashboard')

    const menu = await screen.findByRole('navigation')
    expect(within(menu).getAllByRole('link').map((l) => l.textContent)).toEqual(
      expect.arrayContaining(['Hall Dashboard', 'Halls & Buildings', 'Hall Timetable', 'Maintenance']),
    )
    await user.click(within(menu).getByRole('link', { name: 'Halls & Buildings' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Halls & Buildings' })).toBeInTheDocument()
    expect(await screen.findByRole('table', { name: 'Halls' })).toBeInTheDocument()
  })

  it('keeps the old administrator address working', async () => {
    signIn(testUser)
    mockHalls()
    renderApp('/admin/halls')

    expect(await screen.findByRole('table', { name: 'Halls' })).toBeInTheDocument()
  })
})

/** The hall's own equipment loads after the dialog opens, so wait for its tick. */
async function waitForChecked(box: HTMLElement) {
  const { waitFor } = await import('@testing-library/react')
  await waitFor(() => expect(box).toBeChecked())
}
