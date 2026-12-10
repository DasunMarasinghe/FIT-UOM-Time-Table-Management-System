import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { FreeSlot, Semester } from '../../services/timetableService'

const semester: Semester = {
  id: 'sem-1', academicYear: '2026/2027', number: 1,
  startDate: '2026-10-05', endDate: '2027-02-26', status: 'ACTIVE',
}

const slot: FreeSlot = {
  dayOfWeek: 'TUESDAY', startTime: '10:30:00', endTime: '12:30:00', firstDate: '2026-12-15', dateCount: 9,
  score: 88, reasons: ['Right after IN2101', 'Early in the day'], hallId: 'h1', hallName: 'Lecture Hall 01', spareSeats: 30,
  hallCapacity: 150, hallEquipment: ['Projector', 'Sound system'],
}

const paged = <T,>(items: T[]) => ({ items, page: 1, pageSize: 100, total: items.length })

function setup(user: User, freeSlots: () => Response = () => jsonResponse([slot])) {
  storeSession({ ...makeSession(), user })
  return mockFetch((input) => {
    const { pathname, searchParams } = new URL(input, 'http://localhost')
    switch (pathname) {
      case '/api/v1/semesters':
        return jsonResponse(paged([semester]))
      case '/api/v1/equipment':
        return jsonResponse(paged([{ id: 'eq-projector', name: 'Projector' }, { id: 'eq-board', name: 'Smart board' }]))
      case '/api/v1/me/profile':
        return jsonResponse({ id: user.id, lecturerId: 'lec-1', roles: user.roles })
      case '/api/v1/allocations':
        return searchParams.get('lecturerId')
          ? jsonResponse(paged([
              { offeringId: 'off-1', subjectCode: 'IN2111', subjectName: 'Data Structures', batchName: 'IT 2024 Batch', lecturerId: 'lec-1', lecturerName: 'Dr. Kasun Wijesinghe' },
            ]))
          : jsonResponse(paged([
              { lecturerId: 'lec-2', lecturerName: 'Dr. Nadeesha Perera', role: 'MAIN' },
            ]))
      case '/api/v1/offerings':
        return jsonResponse(paged([
          { id: 'off-9', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'Programming', batchId: 'b1', batchName: 'IT 2024 Batch', expectedStudents: 120 },
        ]))
      case '/api/v1/free-slots':
        return freeSlots()
      default:
        return jsonResponse({ message: `Unexpected ${input}` }, 404)
    }
  })
}

const lecturer: User = { id: 'u-lec', email: 'lecturer@uom.example', fullName: 'Kasun Wijesinghe', roles: ['Lecturer'] }
const coordinator: User = { id: 'u-co', email: 'co@uom.example', fullName: 'Coordinator', roles: ['Coordinator'] }

describe('Free Slot Finder (screen 06)', () => {
  it('a lecturer searches their own classes with a time window and equipment', async () => {
    const fetchMock = setup(lecturer)
    renderApp('/free-slots')

    const form = await screen.findByRole('form', { name: 'Find free slots' })
    const subject = within(form).getByLabelText('Subject and batch')
    await waitFor(() => expect(within(subject).getByRole('option', { name: /IN2111/ })).toBeInTheDocument())
    expect(within(form).queryByLabelText('Lecturer')).not.toBeInTheDocument() // always themselves

    await userEvent.selectOptions(subject, 'off-1')
    await userEvent.type(within(form).getByLabelText('Earliest start (optional)'), '10:00')
    await userEvent.type(within(form).getByLabelText('Latest end (optional)'), '15:00')
    await userEvent.click(await within(form).findByLabelText('Projector'))
    await userEvent.click(within(form).getByRole('button', { name: 'Find free slots' }))

    const results = await screen.findByRole('table', { name: 'Matching slots' })
    expect(within(results).getByText('Lecture Hall 01')).toBeInTheDocument()
    expect(within(results).getByText(/150 seats/)).toBeInTheDocument()
    expect(within(results).getByText('30 spare')).toBeInTheDocument()
    expect(within(results).getByText('Projector, Sound system')).toBeInTheDocument()
    expect(within(results).getByText('Available')).toBeInTheDocument()
    expect(within(results).getByText(/Tuesdays from 15 Dec 2026 \(9 weeks\)/)).toBeInTheDocument()
    expect(within(results).getByText('Right after IN2101 · Early in the day')).toBeInTheDocument()
    expect(within(results).queryByRole('button', { name: 'Select slot' })).not.toBeInTheDocument()

    const call = fetchMock.mock.calls
      .map(([input]) => new URL(String(input), 'http://localhost'))
      .find((u) => u.pathname === '/api/v1/free-slots')!
    expect(call.searchParams.get('lecturerId')).toBe('lec-1')
    expect(call.searchParams.get('offeringId')).toBe('off-1')
    expect(call.searchParams.get('earliestStart')).toBe('10:00')
    expect(call.searchParams.get('latestEnd')).toBe('15:00')
    expect(call.searchParams.getAll('equipment')).toEqual(['eq-projector'])
  })

  it('a coordinator chooses the lecturer and can open the planner', async () => {
    const fetchMock = setup(coordinator)
    renderApp('/free-slots')

    const form = await screen.findByRole('form', { name: 'Find free slots' })
    const subject = within(form).getByLabelText('Subject and batch')
    await waitFor(() => expect(within(subject).getByRole('option', { name: /IN2101/ })).toBeInTheDocument())
    await userEvent.selectOptions(subject, 'off-9')

    const lecturerSelect = within(form).getByLabelText('Lecturer')
    await waitFor(() => expect(lecturerSelect).toHaveValue('lec-2'))

    await userEvent.selectOptions(within(form).getByLabelText('When'), 'ONCE')
    await userEvent.type(within(form).getByLabelText('Date'), '2026-12-16')
    await userEvent.click(within(form).getByRole('button', { name: 'Find free slots' }))

    const results = await screen.findByRole('table', { name: 'Matching slots' })
    expect(within(results).getByText('15 Dec 2026')).toBeInTheDocument()
    expect(within(results).getByRole('button', { name: 'Select slot' })).toBeInTheDocument()

    const call = fetchMock.mock.calls
      .map(([input]) => new URL(String(input), 'http://localhost'))
      .find((u) => u.pathname === '/api/v1/free-slots')!
    expect(call.searchParams.get('lecturerId')).toBe('lec-2')
    expect(call.searchParams.get('recurrence')).toBe('ONCE')
    expect(call.searchParams.get('from')).toBe('2026-12-16')
    expect(call.searchParams.get('to')).toBe('2026-12-16')
  })

  it('shows the API\'s reason, e.g. a backwards time window', async () => {
    setup(lecturer, () =>
      jsonResponse(
        { code: 'VALIDATION', title: 'Validation failed', errors: { LatestEnd: ["'Latest end' must be after 'earliest start'."] } },
        400,
      ),
    )
    renderApp('/free-slots')

    const form = await screen.findByRole('form', { name: 'Find free slots' })
    const subject = within(form).getByLabelText('Subject and batch')
    await waitFor(() => expect(within(subject).getByRole('option', { name: /IN2111/ })).toBeInTheDocument())
    await userEvent.selectOptions(subject, 'off-1')
    await userEvent.click(within(form).getByRole('button', { name: 'Find free slots' }))

    expect(await screen.findByRole('alert')).toHaveTextContent("'Latest end' must be after 'earliest start'.")
  })

  it('students cannot open it', async () => {
    setup({ ...lecturer, roles: ['Student'] })
    renderApp('/free-slots')

    expect(await screen.findByRole('heading', { name: 'Student Dashboard' })).toBeInTheDocument()
  })
})
