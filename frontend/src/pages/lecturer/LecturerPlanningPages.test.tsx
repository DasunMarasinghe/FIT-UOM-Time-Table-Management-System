import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { AvailabilityWindow } from '../../services/allocationService'
import { dayEdit, replaceDay, summariseDay } from './availabilityText'

// Screens 20 (My Availability) and 30 (Lecturer Workload).

const lecturer: User = {
  id: 'lect-1',
  email: 'lecturer@uom.example',
  fullName: 'Kasun Wijesinghe',
  roles: ['Lecturer'],
}

const coordinator: User = { ...lecturer, id: 'coord-1', roles: ['Coordinator'] }

const window_ = (overrides: Partial<AvailabilityWindow>): AvailabilityWindow => ({
  dayOfWeek: 'MONDAY', startTime: '08:15:00', endTime: '12:30:00', available: true, reason: null, ...overrides,
})

const paged = <T,>(items: T[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

function setup({
  user = lecturer,
  windows = [window_({ dayOfWeek: 'TUESDAY', startTime: '13:15:00', endTime: '19:30:00', available: false, reason: 'Department meeting' })],
  linked = true,
  saveStatus = 200,
}: { user?: User; windows?: AvailabilityWindow[]; linked?: boolean; saveStatus?: 200 | 400 } = {}) {
  storeSession({ ...makeSession(), user })
  let saved = windows

  const fetchMock = mockFetch(async (url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    const body = init?.body ? JSON.parse(String(init.body)) : null

    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/me/availability' && !linked) {
      return jsonResponse({ status: 403, code: 'NO_LECTURER_PROFILE', detail: 'Not linked.' }, 403)
    }
    if (pathname === '/api/v1/me/availability' && method === 'GET') {
      return jsonResponse({ lecturerId: 'lec-k', lecturerName: 'Dr. Kasun Wijesinghe', windows: saved })
    }
    if (pathname === '/api/v1/me/availability' && method === 'PUT') {
      if (saveStatus === 400) {
        return jsonResponse({ status: 400, code: 'VALIDATION', errors: { Windows: ['Two windows on the same day overlap.'] } }, 400)
      }
      saved = body.windows
      return jsonResponse({ lecturerId: 'lec-k', lecturerName: 'Dr. Kasun Wijesinghe', windows: saved })
    }
    if (pathname === '/api/v1/me/profile') {
      return jsonResponse({
        fullName: 'Kasun Wijesinghe', email: 'lecturer@uom.example', phoneNumber: null, roles: ['Lecturer'],
        lecturerId: linked ? 'lec-k' : null,
      })
    }
    if (pathname === '/api/v1/semesters') {
      return paged([{ id: 'sem-1', academicYear: '2026/2027', number: 1, startDate: '2026-11-02', endDate: '2027-02-26', status: 'ACTIVE' }])
    }
    if (pathname === '/api/v1/allocations') {
      expect(searchParams.get('lecturerId')).toBe('lec-k')
      return paged([
        { id: 'a1', offeringId: 'off-1', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'OOP', batchName: 'IT 2024 Batch', lecturerId: 'lec-k', lecturerName: 'Dr. Kasun Wijesinghe', weeklyHours: 6, role: 'MAIN' },
        { id: 'a2', offeringId: 'off-2', semesterId: 'sem-1', subjectCode: 'IN2105', subjectName: 'DS', batchName: 'IT 2024 Batch', lecturerId: 'lec-k', lecturerName: 'Dr. Kasun Wijesinghe', weeklyHours: 4, role: 'ASSISTANT' },
      ])
    }
    if (pathname === '/api/v1/sessions') {
      expect(searchParams.get('lecturerId')).toBe('lec-k')
      const session = { offeringId: 'off-1' }
      return paged([{ ...session, id: 's1' }, { ...session, id: 's2' }, { ...session, id: 's3' }])
    }
    return jsonResponse({}, 404)
  })

  return { fetchMock, saved: () => saved }
}

describe('availability helpers', () => {
  it('describes each half of a day', () => {
    const windows = [
      window_({ dayOfWeek: 'WEDNESDAY', startTime: '10:00:00', endTime: '12:00:00', available: true }),
      window_({ dayOfWeek: 'WEDNESDAY', startTime: '13:15:00', endTime: '17:00:00', available: true }),
      window_({ dayOfWeek: 'FRIDAY', startTime: '08:00:00', endTime: '17:00:00', available: false, reason: 'Research time' }),
    ]
    expect(summariseDay(windows, 'MONDAY')).toMatchObject({ morning: 'Any time', afternoon: 'Any time', fullyAvailable: true })
    expect(summariseDay(windows, 'WEDNESDAY')).toMatchObject({ morning: '10:00–12:00', afternoon: '13:15–17:00', fullyAvailable: false })
    expect(summariseDay(windows, 'FRIDAY')).toMatchObject({
      morning: 'Unavailable', afternoon: 'Unavailable 13:15–17:00', notes: 'Research time',
    })
  })

  it('keeps the other half open when one half is limited to some times', () => {
    const edit = dayEdit([], 'THURSDAY')
    edit.morning = { mode: 'only', start: '09:00', end: '11:00' }
    expect(replaceDay([window_({})], edit)).toEqual([
      window_({}),
      window_({ dayOfWeek: 'THURSDAY', startTime: '09:00:00', endTime: '11:00:00' }),
      window_({ dayOfWeek: 'THURSDAY', startTime: '13:15:00', endTime: '19:30:00' }),
    ])
  })
})

describe('My Availability (screen 20)', () => {
  it('shows the week with notes', async () => {
    setup()
    renderApp('/lecturer/availability')

    expect(await screen.findByText('Weekly availability · Dr. Kasun Wijesinghe')).toBeInTheDocument()
    const table = screen.getByRole('table', { name: 'Recurring availability' })
    const tuesday = within(table).getByRole('row', { name: /Tuesday/ })
    expect(tuesday).toHaveTextContent('Any time')
    expect(tuesday).toHaveTextContent('Unavailable')
    expect(tuesday).toHaveTextContent('Department meeting')
    expect(within(within(table).getByRole('row', { name: /Monday/ })).getByText('Available')).toBeInTheDocument()
  })

  it('saves one day and sends the whole week', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    renderApp('/lecturer/availability')

    await user.click(await screen.findByRole('button', { name: 'Edit Availability' }))
    const dialog = screen.getByRole('dialog', { name: 'Edit availability' })
    await user.selectOptions(within(dialog).getByLabelText('Day'), 'FRIDAY')
    await user.selectOptions(within(dialog).getByLabelText('Afternoon (13:15–19:30)'), 'off')
    await user.type(within(dialog).getByLabelText('Reason for change'), 'Research time')
    await user.click(within(dialog).getByRole('button', { name: 'Save availability' }))

    expect(await screen.findByText('Saved your availability for Friday.')).toBeInTheDocument()
    const put = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')!
    expect(JSON.parse(String(put[1]!.body)).windows).toEqual([
      window_({ dayOfWeek: 'TUESDAY', startTime: '13:15:00', endTime: '19:30:00', available: false, reason: 'Department meeting' }),
      window_({ dayOfWeek: 'FRIDAY', startTime: '13:15:00', endTime: '19:30:00', available: false, reason: 'Research time' }),
    ])
    const friday = within(screen.getByRole('table', { name: 'Recurring availability' })).getByRole('row', { name: /Friday/ })
    expect(friday).toHaveTextContent('Research time')
  })

  it('checks limited times and shows the server message', async () => {
    const { fetchMock } = setup({ saveStatus: 400 })
    const user = userEvent.setup()
    renderApp('/lecturer/availability')

    await user.click(await screen.findByRole('button', { name: 'Edit Availability' }))
    const dialog = screen.getByRole('dialog', { name: 'Edit availability' })
    await user.selectOptions(within(dialog).getByLabelText('Morning (08:15–12:30)'), 'only')
    await user.clear(within(dialog).getByLabelText('Morning until'))
    await user.type(within(dialog).getByLabelText('Morning until'), '08:00')
    await user.click(within(dialog).getByRole('button', { name: 'Save availability' }))

    expect(within(dialog).getByLabelText('Morning (08:15–12:30)')).toHaveAccessibleDescription(
      'The end time must be after the start time.',
    )
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false)

    await user.clear(within(dialog).getByLabelText('Morning until'))
    await user.type(within(dialog).getByLabelText('Morning until'), '11:00')
    await user.click(within(dialog).getByRole('button', { name: 'Save availability' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Two windows on the same day overlap.')
  })

  it('explains when the account is not linked', async () => {
    setup({ linked: false })
    renderApp('/lecturer/availability')
    expect(await screen.findByText(/not linked to a lecturer record yet/)).toBeInTheDocument()
  })
})

describe('Lecturer Workload (screen 30)', () => {
  it('shows hours, subjects and sessions from my allocations', async () => {
    setup()
    renderApp('/lecturer/workload')

    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Weekly teaching').previousSibling).toHaveTextContent('10 h')
    expect(within(summary).getByText('Assigned subjects').previousSibling).toHaveTextContent('2')
    expect(within(summary).getByText('Student batch').previousSibling).toHaveTextContent('1')

    const table = screen.getByRole('table', { name: 'My subject allocations' })
    const oop = within(table).getByRole('row', { name: /IN2101/ })
    expect(oop).toHaveTextContent('6 hours')
    expect(oop).toHaveTextContent('3 sessions')
    expect(within(oop).getByText('Assigned')).toBeInTheDocument()
    const ds = within(table).getByRole('row', { name: /IN2105/ })
    expect(ds).toHaveTextContent('(assistant)')
    expect(within(ds).getByText('Not timetabled yet')).toBeInTheDocument()
  })

  it('shows both new pages in the lecturer menu', async () => {
    setup()
    renderApp('/lecturer/workload')
    const nav = await screen.findByRole('navigation')
    expect(within(nav).getByRole('link', { name: /My Availability/ })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: /My Workload/ })).toBeInTheDocument()
  })

  it('keeps a coordinator out of the lecturer pages', async () => {
    setup({ user: coordinator })
    renderApp('/lecturer/workload')
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Lecturer Workload' })).not.toBeInTheDocument())
    expect(await screen.findByRole('heading', { name: 'Coordinator Dashboard' })).toBeInTheDocument()
  })
})
