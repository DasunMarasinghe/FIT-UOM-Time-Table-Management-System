import { fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession, testUser } from '../../test/helpers'

// Screen 36: Hall Details.

const hall = { id: 'h1', name: 'Hall 01', buildingId: 'b1', buildingName: 'Building A', capacity: 150, hallType: 'LECTURE_HALL' }

const equipment = [
  { id: 'r1', hallId: 'h1', equipmentId: 'e1', equipmentName: 'Projector', quantity: 1, condition: 'WORKING' },
  { id: 'r2', hallId: 'h1', equipmentId: 'e2', equipmentName: 'PCs', quantity: 40, condition: 'NEEDS_REPAIR' },
]

const availability = [
  { id: 'a2', hallId: 'h1', dayOfWeek: 'TUESDAY', startTime: '13:00:00', endTime: '17:00:00', available: false, effectiveFrom: '2027-01-01', effectiveTo: '2027-06-30' },
  { id: 'a1', hallId: 'h1', dayOfWeek: 'MONDAY', startTime: '08:00:00', endTime: '12:00:00', available: true, effectiveFrom: null, effectiveTo: null },
]

const types = [{ id: 'e1', name: 'Projector' }, { id: 'e2', name: 'PCs' }, { id: 'e3', name: 'Smart board' }]

const paged = (items: unknown[]) => jsonResponse({ items, total: items.length })

function setup(options: { overlap?: boolean } = {}) {
  storeSession({ ...makeSession(), user: testUser })
  const writes: { method: string; path: string; body: unknown }[] = []
  mockFetch(async (url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      writes.push({ method, path: pathname, body: init?.body ? JSON.parse(String(init.body)) : null })
      if (method === 'DELETE') return new Response(null, { status: 204 })
      if (options.overlap && pathname.endsWith('/availability')) {
        return jsonResponse(
          { status: 409, code: 'OVERLAP', detail: 'This hall already has a Monday window 08:00–12:00 that overlaps. Change or remove it first.' },
          409,
        )
      }
      return jsonResponse({ id: 'new', equipmentName: 'Smart board' }, method === 'POST' ? 201 : 200)
    }
    switch (pathname) {
      case '/api/v1/halls/h1':
        return jsonResponse(hall)
      case '/api/v1/halls/h1/equipment':
        return jsonResponse(equipment)
      case '/api/v1/halls/h1/availability':
        return jsonResponse(availability)
      case '/api/v1/equipment':
        return paged(types)
      default:
        return jsonResponse(testUser)
    }
  })
  return { writes }
}

afterEach(() => vi.restoreAllMocks())

describe('Hall Details', () => {
  it('shows the hall, its equipment and its opening hours', async () => {
    setup()
    renderApp('/halls/h1')

    expect(await screen.findByRole('heading', { level: 1, name: 'Hall Details' })).toBeInTheDocument()
    const summary = await screen.findByRole('region', { name: 'Hall summary' })
    expect(within(summary).getByText('150 seats')).toBeInTheDocument()
    expect(within(summary).getByText('Lecture hall')).toBeInTheDocument()

    const equipmentTable = screen.getByRole('table', { name: 'Equipment' })
    expect(within(equipmentTable).getByText('Working')).toBeInTheDocument()
    expect(within(equipmentTable).getByText('Needs repair')).toBeInTheDocument()

    // Monday comes before Tuesday, whatever order the API answers in.
    const windows = within(screen.getByRole('table', { name: 'Availability' })).getAllByRole('row').slice(1)
    expect(windows[0]).toHaveTextContent('Monday')
    expect(windows[0]).toHaveTextContent('08:00–12:00')
    expect(windows[0]).toHaveTextContent('Open')
    expect(windows[0]).toHaveTextContent('Always')
    expect(windows[1]).toHaveTextContent('Tuesday')
    expect(windows[1]).toHaveTextContent('Closed')
    expect(windows[1]).toHaveTextContent('1 Jan 2027 to 30 Jun 2027')
  })

  it('adds, edits and removes equipment', async () => {
    const { writes } = setup()
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const user = userEvent.setup()
    renderApp('/halls/h1')

    // Add: only equipment the hall does not have yet is offered.
    await user.click(await screen.findByRole('button', { name: '+ Add equipment' }))
    let dialog = screen.getByRole('dialog', { name: 'Manage equipment' })
    const offered = within(within(dialog).getByLabelText('Equipment')).getAllByRole('option').map((o) => o.textContent)
    expect(offered).toEqual(['Choose the equipment', 'Smart board'])

    await user.click(within(dialog).getByRole('button', { name: 'Save equipment' }))
    expect(within(dialog).getByText('Choose the equipment.')).toBeInTheDocument()
    expect(writes).toHaveLength(0)

    await user.selectOptions(within(dialog).getByLabelText('Equipment'), 'e3')
    await user.clear(within(dialog).getByLabelText('Quantity'))
    await user.type(within(dialog).getByLabelText('Quantity'), '2')
    await user.click(within(dialog).getByRole('button', { name: 'Save equipment' }))
    expect(await screen.findByText('Added Smart board in Hall 01.')).toBeInTheDocument()

    // Edit: the equipment itself cannot change.
    await user.click(screen.getByRole('button', { name: 'Edit PCs' }))
    dialog = screen.getByRole('dialog', { name: 'Manage equipment' })
    expect(within(dialog).getByLabelText('Equipment')).toBeDisabled()
    await user.selectOptions(within(dialog).getByLabelText('Condition'), 'OUT_OF_ORDER')
    await user.click(within(dialog).getByRole('button', { name: 'Save equipment' }))
    expect(await screen.findByText(/Updated .* in Hall 01\./)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Remove Projector' }))
    expect(await screen.findByText('Removed Projector from Hall 01.')).toBeInTheDocument()

    expect(writes).toEqual([
      { method: 'POST', path: '/api/v1/halls/h1/equipment', body: { equipmentId: 'e3', quantity: 2, condition: 'WORKING' } },
      { method: 'PUT', path: '/api/v1/halls/h1/equipment/r2', body: { equipmentId: 'e2', quantity: 40, condition: 'OUT_OF_ORDER' } },
      { method: 'DELETE', path: '/api/v1/halls/h1/equipment/r1', body: null },
    ])
  })

  it('sets and removes opening hours', async () => {
    const { writes } = setup()
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const user = userEvent.setup()
    renderApp('/halls/h1')

    await user.click(await screen.findByRole('button', { name: '+ Set availability' }))
    const dialog = screen.getByRole('dialog', { name: 'Set hall availability' })

    // The end must come after the start.
    await user.selectOptions(within(dialog).getByLabelText('Day'), 'WEDNESDAY')
    fireEvent.change(within(dialog).getByLabelText('From'), { target: { value: '12:00' } })
    fireEvent.change(within(dialog).getByLabelText('Until'), { target: { value: '09:00' } })
    await user.click(within(dialog).getByRole('button', { name: 'Save availability' }))
    expect(within(dialog).getByText('The end time must be after the start time.')).toBeInTheDocument()
    expect(writes).toHaveLength(0)

    fireEvent.change(within(dialog).getByLabelText('From'), { target: { value: '09:00' } })
    fireEvent.change(within(dialog).getByLabelText('Until'), { target: { value: '12:00' } })
    await user.selectOptions(within(dialog).getByLabelText('Availability'), 'closed')
    await user.click(within(dialog).getByRole('button', { name: 'Save availability' }))
    expect(await screen.findByText("Saved Hall 01's closed hours for Wednesday.")).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Remove Monday 08:00' }))
    expect(await screen.findByText(/Removed the Monday 08:00–12:00 window of Hall 01\./)).toBeInTheDocument()

    expect(writes).toEqual([
      {
        method: 'POST',
        path: '/api/v1/halls/h1/availability',
        body: { dayOfWeek: 'WEDNESDAY', startTime: '09:00:00', endTime: '12:00:00', available: false, effectiveFrom: null, effectiveTo: null },
      },
      { method: 'DELETE', path: '/api/v1/halls/h1/availability/a1', body: null },
    ])
  })

  it('shows the API message when a window overlaps another', async () => {
    setup({ overlap: true })
    const user = userEvent.setup()
    renderApp('/halls/h1')

    await user.click(await screen.findByRole('button', { name: '+ Set availability' }))
    const dialog = screen.getByRole('dialog', { name: 'Set hall availability' })
    await user.click(within(dialog).getByRole('button', { name: 'Save availability' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('overlaps')
  })
})
