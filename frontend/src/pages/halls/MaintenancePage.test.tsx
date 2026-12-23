import { fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'

// Screen 24: Hall Maintenance.

const manager: User = { id: 'hm-1', email: 'halls@uom.example', fullName: 'Hall Manager', roles: ['HallManager'] }

const day = 24 * 60 * 60 * 1000
const at = (offsetDays: number) => new Date(Date.now() + offsetDays * day).toISOString()

const halls = [
  { hallId: 'h1', name: 'Hall 01', buildingId: 'b1', buildingName: 'Building A', capacity: 150, hallType: 'LECTURE_HALL', equipment: [], status: 'AVAILABLE', maintenanceUntil: null },
  { hallId: 'h3', name: 'Hall 03', buildingId: 'b2', buildingName: 'Building B', capacity: 180, hallType: 'LECTURE_HALL', equipment: [], status: 'MAINTENANCE', maintenanceUntil: at(5) },
]

const records = [
  { id: 'm1', hallId: 'h3', hallName: 'Hall 03', startsAt: at(-1), endsAt: at(5), reason: 'Projector maintenance' },
  { id: 'm2', hallId: 'h1', hallName: 'Hall 01', startsAt: at(-20), endsAt: at(-18), reason: 'Repainting' },
  // Somebody else's hall: not shown.
  { id: 'm9', hallId: 'hx', hallName: 'Auditorium', startsAt: at(-1), endsAt: at(2), reason: 'Not mine' },
]

const affected = [
  { occurrenceId: 'o1', date: '2027-01-18', startTime: '08:15:00', endTime: '10:15:00', subjectCode: 'IN2101', batchName: 'IT 2024 Batch', groupNumber: null, lecturerName: 'Dr. Kasun Wijesinghe', sessionType: 'LECTURE', isOnline: false },
  { occurrenceId: 'o2', date: '2027-01-19', startTime: '10:30:00', endTime: '12:30:00', subjectCode: 'IN2111', batchName: 'IT 2024 Batch', groupNumber: 2, lecturerName: 'Ms. Ishara Fernando', sessionType: 'LAB', isOnline: false },
]

const paged = (items: unknown[]) => jsonResponse({ items, total: items.length })

function setup() {
  storeSession({ ...makeSession(), user: manager })
  const writes: { method: string; path: string; body: unknown }[] = []
  mockFetch(async (url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      writes.push({ method, path: pathname, body: init?.body ? JSON.parse(String(init.body)) : null })
      if (method === 'DELETE') return new Response(null, { status: 204 })
      if (pathname === '/api/v1/maintenance') {
        return jsonResponse({ id: 'new', hallId: 'h1', hallName: 'Hall 01', startsAt: at(10), endsAt: at(12), reason: 'Rewiring', affectedClasses: [affected[0]] }, 201)
      }
      if (pathname.endsWith('/relocate-classes')) return jsonResponse({ moved: 2, notPlaced: 0, failed: 0 })
      return jsonResponse({})
    }
    switch (pathname) {
      case '/api/v1/dashboard/hall':
        return jsonResponse({
          managedHalls: 2, availableHalls: 1, underMaintenance: 1, todaysBookings: 0, halls,
          displacedSessions: [{ maintenanceId: 'm1', hallId: 'h3', hallName: 'Hall 03', startsAt: records[0].startsAt, endsAt: records[0].endsAt, reason: 'Projector maintenance', classesAffected: 2 }],
          upcomingExams: [],
        })
      case '/api/v1/maintenance':
        return paged(records)
      case '/api/v1/maintenance/m1':
        return jsonResponse({ ...records[0], recordedByName: 'Hall Manager', affectedClasses: affected })
      case '/api/v1/maintenance/m1/relocation-plan':
        return jsonResponse({
          placedCount: 2, unplacedCount: 0,
          moves: affected.map((c) => ({ class: { ...c, occurrenceId: c.occurrenceId }, newHall: { hallName: 'Hall 02', capacity: 160 }, note: null })),
        })
      default:
        return jsonResponse(manager)
    }
  })
  return { writes }
}

afterEach(() => vi.restoreAllMocks())

describe('Hall Maintenance', () => {
  it('lists the closures of the managed halls and filters them', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/hall/maintenance')

    const table = await screen.findByRole('table', { name: 'Maintenance records' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(2) // the other manager's hall is left out
    expect(within(rows[0]).getByText('Hall 03')).toBeInTheDocument()
    expect(within(rows[0]).getByText('Active')).toBeInTheDocument()
    expect(within(rows[0]).getAllByRole('cell')[3]).toHaveTextContent('2')
    expect(within(rows[1]).getByText('Completed')).toBeInTheDocument()
    expect(within(rows[1]).getAllByRole('cell')[3]).toHaveTextContent('—')

    const summary = screen.getByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Closed now').previousSibling).toHaveTextContent('1')
    expect(within(summary).getByText('Classes affected').previousSibling).toHaveTextContent('2')

    await user.selectOptions(screen.getByLabelText('Status'), 'COMPLETED')
    const filtered = screen.getByRole('table', { name: 'Maintenance records' })
    expect(within(filtered).getAllByRole('row').slice(1)).toHaveLength(1)
    expect(within(filtered).getByText('Repainting')).toBeInTheDocument()
  })

  it('shows the affected classes and moves them', async () => {
    const { writes } = setup()
    const user = userEvent.setup()
    renderApp('/hall/maintenance')

    await user.click(await screen.findByRole('button', { name: 'Details for Hall 03, Projector maintenance' }))
    const details = screen.getByRole('dialog', { name: 'Details — Hall 03' })
    const list = await within(details).findByRole('list', { name: 'Affected sessions' })
    expect(within(list).getAllByRole('listitem')).toHaveLength(2)
    expect(within(list).getByText(/IN2111 · IT 2024 Batch · G2/)).toBeInTheDocument()

    await user.click(within(details).getByRole('button', { name: 'Move classes' }))
    const move = await screen.findByRole('dialog', { name: 'Move classes — Hall 03' })
    expect(await within(move).findAllByText('→ Hall 02')).toHaveLength(2)
    await user.click(within(move).getByRole('button', { name: 'Move classes' }))

    expect(await screen.findByText('Moved 2 classes out of Hall 03.')).toBeInTheDocument()
    expect(writes).toEqual([{ method: 'POST', path: '/api/v1/maintenance/m1/relocate-classes', body: {} }])
  })

  it('records a closure and shows what it affects', async () => {
    const { writes } = setup()
    const user = userEvent.setup()
    renderApp('/hall/maintenance')

    await user.click(await screen.findByRole('button', { name: '+ Record maintenance' }))
    const dialog = screen.getByRole('dialog', { name: 'Record maintenance' })

    await user.click(within(dialog).getByRole('button', { name: 'Record maintenance' }))
    expect(within(dialog).getByText('Choose a hall.')).toBeInTheDocument()
    expect(within(dialog).getByText('Choose when the maintenance starts.')).toBeInTheDocument()
    expect(within(dialog).getByText('Say why the hall is closed.')).toBeInTheDocument()
    expect(writes).toHaveLength(0)

    await user.selectOptions(within(dialog).getByLabelText('Hall'), 'h1')
    fireEvent.change(within(dialog).getByLabelText('From'), { target: { value: '2027-01-18T08:00' } })
    fireEvent.change(within(dialog).getByLabelText('To'), { target: { value: '2027-01-18T07:00' } })
    await user.type(within(dialog).getByLabelText('Reason'), 'Rewiring')
    await user.click(within(dialog).getByRole('button', { name: 'Record maintenance' }))
    expect(within(dialog).getByText('The end must be after the start.')).toBeInTheDocument()

    fireEvent.change(within(dialog).getByLabelText('To'), { target: { value: '2027-01-19T17:00' } })
    await user.click(within(dialog).getByRole('button', { name: 'Record maintenance' }))

    expect(await screen.findByText('Recorded maintenance for Hall 01. 1 upcoming class is affected.')).toBeInTheDocument()
    // Entered as Sri Lanka time (UTC+5:30).
    expect(writes).toEqual([
      {
        method: 'POST',
        path: '/api/v1/maintenance',
        body: { hallId: 'h1', startsAt: '2027-01-18T02:30:00.000Z', endsAt: '2027-01-19T11:30:00.000Z', reason: 'Rewiring' },
      },
    ])
    // The affected classes open straight away, so they can be moved.
    expect(await screen.findByRole('dialog', { name: 'Details — Hall 01' })).toBeInTheDocument()
  })

  it('deletes a record when the manager agrees', async () => {
    const { writes } = setup()
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const user = userEvent.setup()
    renderApp('/hall/maintenance')

    await user.click(await screen.findByRole('button', { name: 'Details for Hall 03, Projector maintenance' }))
    const details = screen.getByRole('dialog', { name: 'Details — Hall 03' })
    await user.click(await within(details).findByRole('button', { name: 'Delete record' }))

    expect(await screen.findByText('Deleted the maintenance record for Hall 03.')).toBeInTheDocument()
    expect(writes).toEqual([{ method: 'DELETE', path: '/api/v1/maintenance/m1', body: null }])
  })
})
