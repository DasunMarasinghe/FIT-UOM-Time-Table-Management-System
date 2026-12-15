import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'

const departments = [
  { id: 'd-it', code: 'IT', name: 'Information Technology' },
  { id: 'd-cm', code: 'CM', name: 'Computational Mathematics' },
]

const semesters = [
  { id: 's1', academicYear: '2026/2027', number: 1, startDate: '2026-09-07', endDate: '2027-01-29', status: 'ACTIVE' },
]

const startLecturers = [
  { id: 'l-1', fullName: 'Nimal Perera', email: 'nimal@uom.example', userId: 'u-9', departmentId: 'd-it', departmentCode: 'IT', title: 'Dr.', maxWeeklyHours: 20 },
  { id: 'l-2', fullName: 'Kamala Silva', email: null, userId: null, departmentId: 'd-cm', departmentCode: 'CM', title: 'Prof.', maxWeeklyHours: 16 },
]

const workload = [
  { lecturerId: 'l-1', lecturerName: 'Dr. Nimal Perera', departmentCode: 'IT', maxWeeklyHours: 20, plannedWeeklyHours: 12, averageWeekHours: 12, busiestWeekHours: 12, busiestWeek: null, loadPercent: 60, status: 'OK', canTakeMore: true },
  { lecturerId: 'l-2', lecturerName: 'Prof. Kamala Silva', departmentCode: 'CM', maxWeeklyHours: 16, plannedWeeklyHours: 15, averageWeekHours: 15, busiestWeekHours: 15, busiestWeek: null, loadPercent: 94, status: 'NEAR', canTakeMore: true },
]

const paged = (items: unknown[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

function setup() {
  storeSession(makeSession())
  const lecturers = [...startLecturers]
  const requests: { method: string; path: string; body?: Record<string, unknown> }[] = []

  mockFetch((url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    const body = init?.body ? (JSON.parse(String(init.body)) as Record<string, unknown>) : undefined
    requests.push({ method, path: pathname, body })

    if (pathname === '/api/v1/departments') return paged(departments)
    if (pathname === '/api/v1/semesters') return paged(semesters)
    if (pathname === '/api/v1/workload') return paged(workload)
    if (pathname === '/api/v1/lecturers/l-2/availability') {
      return jsonResponse({
        lecturerId: 'l-2',
        lecturerName: 'Prof. Kamala Silva',
        windows: [{ dayOfWeek: 'FRIDAY', startTime: '13:00:00', endTime: '17:00:00', available: false, reason: 'Research' }],
      })
    }
    if (pathname === '/api/v1/lecturers' && method === 'GET') return paged(lecturers)
    if (pathname === '/api/v1/lecturers' && method === 'POST') {
      const created = { id: 'l-new', departmentCode: 'IT', ...body } as (typeof lecturers)[number]
      lecturers.push(created)
      return jsonResponse(created, 201)
    }
    if (pathname.startsWith('/api/v1/lecturers/') && method === 'PUT') {
      const i = lecturers.findIndex((l) => pathname.endsWith(l.id))
      lecturers[i] = { ...lecturers[i], ...(body as object) }
      return jsonResponse(lecturers[i])
    }
    return jsonResponse({}, 404)
  })

  renderApp('/admin/lecturers')
  return requests
}

describe('Lecturer Profiles page', () => {
  it('shows the summary and each lecturer with load and availability', async () => {
    setup()

    expect(await screen.findByRole('heading', { name: 'Lecturer Profiles', level: 1 })).toBeInTheDocument()
    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(summary).toHaveTextContent('2Active lecturers')
    expect(summary).toHaveTextContent('2Departments')
    expect(summary).toHaveTextContent('1Teaching loads to review')

    const nimal = screen.getByRole('row', { name: /Dr\. Nimal Perera/ })
    expect(nimal).toHaveTextContent('Information Technology')
    expect(nimal).toHaveTextContent('12 of 20 hours')
    expect(nimal).toHaveTextContent('Can take more')
    expect(screen.getByRole('row', { name: /Prof\. Kamala Silva/ })).toHaveTextContent('Near limit')
  })

  it('filters by search, department and load status', async () => {
    setup()
    await screen.findByRole('row', { name: /Nimal/ })

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Teaching load status' }), 'NEAR')
    expect(screen.queryByRole('row', { name: /Nimal/ })).not.toBeInTheDocument()
    expect(screen.getByRole('row', { name: /Kamala/ })).toBeInTheDocument()

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Teaching load status' }), '')
    await userEvent.type(screen.getByRole('searchbox', { name: 'Search lecturers' }), 'nimal@')
    expect(screen.queryByRole('row', { name: /Kamala/ })).not.toBeInTheDocument()

    await userEvent.clear(screen.getByRole('searchbox', { name: 'Search lecturers' }))
    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Department' }), 'd-cm')
    expect(screen.queryByRole('row', { name: /Nimal/ })).not.toBeInTheDocument()
  })

  it('shows the profile with availability and keeps the linked account when saving', async () => {
    const requests = setup()
    await userEvent.click(await screen.findByRole('button', { name: 'View profile Dr. Nimal Perera' }))
    let dialog = screen.getByRole('dialog', { name: 'Manage lecturer profile' })
    await userEvent.clear(within(dialog).getByLabelText('Max weekly hours'))
    await userEvent.type(within(dialog).getByLabelText('Max weekly hours'), '18')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save lecturer' }))

    expect(await screen.findByRole('dialog', { name: 'Lecturer saved' })).toBeInTheDocument()
    expect(requests.find((r) => r.method === 'PUT')).toMatchObject({
      path: '/api/v1/lecturers/l-1',
      body: { userId: 'u-9', maxWeeklyHours: 18, title: 'Dr.' },
    })
    await userEvent.click(screen.getByRole('button', { name: 'Continue' }))

    await userEvent.click(screen.getByRole('button', { name: 'View profile Prof. Kamala Silva' }))
    dialog = screen.getByRole('dialog', { name: 'Manage lecturer profile' })
    expect(await within(dialog).findByText(/Not available Friday 13:00–17:00 · Research/)).toBeInTheDocument()
  })

  it('checks the email, then adds a lecturer', async () => {
    const requests = setup()
    await screen.findByRole('row', { name: /Nimal/ })
    await userEvent.click(screen.getByRole('button', { name: '+ Add Lecturer' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage lecturer profile' })

    await userEvent.type(within(dialog).getByLabelText('Name'), 'Ruwan Fernando')
    await userEvent.type(within(dialog).getByLabelText('Email'), 'not-an-email')
    await userEvent.selectOptions(within(dialog).getByLabelText('Department'), 'd-it')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save lecturer' }))
    expect(within(dialog).getByText('Enter a valid email address.')).toBeInTheDocument()

    await userEvent.clear(within(dialog).getByLabelText('Email'))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save lecturer' }))

    expect(await screen.findByRole('dialog', { name: 'Lecturer saved' })).toHaveTextContent(
      "Dr. Ruwan Fernando's profile is added.",
    )
    expect(requests.find((r) => r.method === 'POST')?.body).toEqual({
      fullName: 'Ruwan Fernando', email: null, userId: null, departmentId: 'd-it', title: 'Dr.', maxWeeklyHours: 20,
    })
    await waitFor(() => expect(screen.getByRole('row', { name: /Ruwan Fernando/ })).toBeInTheDocument())
  })
})
