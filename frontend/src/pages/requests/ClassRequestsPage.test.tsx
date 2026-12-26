import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { ClassRequest } from '../../services/requestsService'
import { stageLabel } from './requestText'

// Screens 05 (Class Requests Management), 21 (Lecturer Requests) and 27 (Representative Requests).

const lecturer: User = { id: 'lect-1', email: 'l@uom.example', fullName: 'Kasun Wijesinghe', roles: ['Lecturer'] }
const coordinator: User = { ...lecturer, id: 'coord-1', fullName: 'Coord', roles: ['Coordinator'] }
const rep: User = { ...lecturer, id: 'rep-1', fullName: 'Nimali', roles: ['Student', 'StudentRep'] }

const paged = <T,>(items: T[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

const request = (overrides: Partial<ClassRequest> = {}): ClassRequest => ({
  id: 'r1', type: 'EXTRA', status: 'PENDING', requestedBy: 'Kasun Wijesinghe', requestedById: 'lect-1', offeringId: 'off-1',
  subjectCode: 'IN2101', subjectName: 'OOP', batchId: 'b1', batchName: 'IT 2024 Batch',
  lecturerId: 'lec-k', lecturerName: 'Dr. Kasun Wijesinghe', hallId: 'h1', hallName: 'Lab 1',
  date: '2026-11-20', startTime: '10:00:00', endTime: '12:00:00', isOnline: false, groupNumber: null,
  purpose: 'Catch up', participants: null, replacesOccurrenceId: null, requiredApprovals: 1,
  approvalsGiven: 0, decisionComment: null, sessionId: null, createdAt: '2026-11-10T08:00:00Z', approvals: [],
  ...overrides,
})

function setup(user: User, requests: ClassRequest[]) {
  storeSession({ ...makeSession(), user })
  const fetchMock = mockFetch(async (url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/class-requests' && method === 'GET') return paged(requests)
    if (pathname === '/api/v1/class-requests' && method === 'POST') {
      return jsonResponse({ request: request({ id: 'new' }), check: { hasHardClashes: false, hardClashes: [], warnings: [] } }, 201)
    }
    if (pathname === '/api/v1/class-requests/r1/approve') {
      return jsonResponse({ request: request({ status: 'APPROVED' }), check: null })
    }
    if (pathname === '/api/v1/class-requests/r1/reject') return jsonResponse(request({ status: 'REJECTED' }))
    if (pathname === '/api/v1/me/profile') {
      return jsonResponse({
        fullName: user.fullName, email: user.email, phoneNumber: null, roles: user.roles,
        lecturerId: 'lec-k', batchName: 'IT 2024 Batch',
      })
    }
    if (pathname === '/api/v1/semesters') {
      return paged([{ id: 'sem-1', academicYear: '2026/2027', number: 1, startDate: '2026-11-02', endDate: '2027-02-26', status: 'ACTIVE' }])
    }
    if (pathname === '/api/v1/offerings') {
      return paged([{ id: 'off-1', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'OOP', batchId: 'b1', batchName: 'IT 2024 Batch' }])
    }
    if (pathname === '/api/v1/allocations') {
      return paged([{ id: 'a1', offeringId: 'off-1', semesterId: 'sem-1', lecturerId: 'lec-k' }])
    }
    if (pathname === '/api/v1/halls') return paged([{ id: 'h1', name: 'Lab 1', capacity: 60 }])
    return jsonResponse({}, 404)
  })
  return fetchMock
}

describe('request text', () => {
  it('names the stage of a representative request', () => {
    expect(stageLabel('PENDING', 0, 1)).toBe('Coordinator review')
    expect(stageLabel('PENDING', 1, 2)).toBe('Approval 2 of 2')
    expect(stageLabel('APPROVED', 1, 1)).toBe('Scheduled')
  })
})

describe('Class Requests Management (screen 05)', () => {
  it('does not let a coordinator decide their own request', async () => {
    setup(coordinator, [request({ requestedById: 'coord-1' })])
    const user = userEvent.setup()
    renderApp('/coordinator/requests')

    await user.click(await screen.findByRole('button', { name: /^View IN2101/ }))
    expect(screen.getByText(/This is your own request/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Approve' })).not.toBeInTheDocument()
  })

  it('counts the requests and approves a pending one', async () => {
    const fetchMock = setup(coordinator, [request(), request({ id: 'r2', status: 'REJECTED' })])
    const user = userEvent.setup()
    renderApp('/coordinator/requests')

    const table = await screen.findByRole('table', { name: 'Class requests' })
    expect(within(table).getAllByRole('row')).toHaveLength(3)
    expect(within(screen.getByRole('region', { name: 'Summary' })).getByText('Total requests')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Review IN2101 Extra Class' }))
    const dialog = screen.getByRole('dialog', { name: /Request — IN2101/ })
    await user.click(within(dialog).getByRole('button', { name: 'Approve' }))

    expect(await screen.findByText('IN2101 · Extra Class was approved.')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([u]) => String(u).includes('/r1/approve'))).toBe(true)
  })

  it('asks for a reason before rejecting', async () => {
    setup(coordinator, [request()])
    const user = userEvent.setup()
    renderApp('/coordinator/requests')

    await user.click(await screen.findByRole('button', { name: 'Review IN2101 Extra Class' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Reject' }))
    expect(screen.getByText('Give a reason so the requester knows what to change.')).toBeInTheDocument()
  })
})

describe('Lecturer Requests (screen 21)', () => {
  it('sends a new class request for an allocated subject', async () => {
    const fetchMock = setup(lecturer, [])
    const user = userEvent.setup()
    renderApp('/lecturer/requests')

    await user.click(await screen.findByRole('button', { name: '+ Request Class' }))
    const dialog = await screen.findByRole('dialog', { name: 'Request class' })
    await user.type(await within(dialog).findByLabelText('Date'), '2026-11-20')
    await user.type(within(dialog).getByLabelText('Start time'), '10:00')
    await user.type(within(dialog).getByLabelText('End time'), '12:00')
    await user.type(within(dialog).getByLabelText('Purpose'), 'Catch up')
    await user.click(within(dialog).getByRole('button', { name: 'Send request' }))

    expect(await screen.findByText(/Your extra class request for IN2101/)).toBeInTheDocument()
    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect(JSON.parse(String(post[1]!.body))).toMatchObject({
      type: 'EXTRA', offeringId: 'off-1', hallId: 'h1', date: '2026-11-20', startTime: '10:00:00', endTime: '12:00:00',
    })
  })
})

describe('Who can withdraw a request', () => {
  it('lets the requester withdraw it, but not the coordinator', async () => {
    setup(lecturer, [request()])
    const own = renderApp('/lecturer/requests')
    await userEvent.click(await screen.findByRole('button', { name: 'View IN2101 Extra Class' }))
    expect(within(screen.getByRole('dialog')).getByRole('button', { name: 'Withdraw request' })).toBeInTheDocument()
    own.unmount()
    localStorage.clear()

    setup(coordinator, [request()])
    renderApp('/coordinator/requests')
    await userEvent.click(await screen.findByRole('button', { name: 'Review IN2101 Extra Class' }))
    expect(within(screen.getByRole('dialog')).queryByRole('button', { name: 'Withdraw request' })).not.toBeInTheDocument()
  })
})

describe('Representative Requests (screen 27)', () => {
  it('shows the stage and only offers revision requests', async () => {
    setup(rep, [request({ type: 'REVISION', requestedBy: 'Nimali', requestedById: 'rep-1' })])
    const user = userEvent.setup()
    renderApp('/student/requests')

    const table = await screen.findByRole('table', { name: 'Class requests' })
    expect(within(table).getByText('Coordinator review')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: '+ Request Revision' }))
    const dialog = await screen.findByRole('dialog', { name: 'Request revision' })
    const type = within(dialog).getByLabelText('Type')
    expect(type).toBeDisabled()
    expect(type).toHaveValue('REVISION')
  })
})
