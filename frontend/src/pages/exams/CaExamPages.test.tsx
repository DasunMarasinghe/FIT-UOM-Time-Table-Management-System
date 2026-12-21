import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { Exam, ExamOption, ExamSummary } from '../../services/examsService'
import { examState, lengthLabel, roomCount, semesterWeeks } from './examText'

// Screens 40 (CA Exams), 40A–40C (Schedule CA exam) and 41 (CA Exam Details).

const lecturer: User = { id: 'lect-1', email: 'l@uom.example', fullName: 'Kasun Wijesinghe', roles: ['Lecturer'] }
const coordinator: User = { ...lecturer, id: 'coord-1', fullName: 'Coord', roles: ['Coordinator'] }
const manager: User = { ...lecturer, id: 'hm-1', fullName: 'Hall Manager', roles: ['HallManager'] }

const paged = <T,>(items: T[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

const summary = (overrides: Partial<ExamSummary> = {}): ExamSummary => ({
  id: 'ex1', offeringId: 'off-1', subjectCode: 'IN2101', subjectName: 'Data Structures and Algorithms',
  batchName: 'IT 2024 Batch', date: '2099-11-03', startTime: '10:15:00', endTime: '11:45:00',
  durationMinutes: 90, venueType: 'COMPUTER_LAB', roomCount: 3, seatedStudents: 150, status: 'SCHEDULED',
  ...overrides,
})

const rooms = [
  { hallId: 'lab2', hallName: 'LAB2', buildingName: 'FIT Annex', capacity: 60, usableSeats: 60, firstIndex: '244001A', lastIndex: '244060H', studentCount: 60 },
  { hallId: 'lab3', hallName: 'LAB3', buildingName: 'FIT Annex', capacity: 60, usableSeats: 60, firstIndex: '244061I', lastIndex: '244120P', studentCount: 60 },
  { hallId: 'ai', hallName: 'AI LAB', buildingName: 'FIT Annex', capacity: 40, usableSeats: 40, firstIndex: '244121Q', lastIndex: '244150T', studentCount: 30 },
]

const option = (overrides: Partial<ExamOption> = {}): ExamOption => ({
  date: '2099-11-03', startTime: '10:15:00', endTime: '11:45:00', score: 90,
  reasons: ['3 labs · 160 seats', 'One building', 'No other CA exam for the batch that day'],
  totalSeats: 160, oneBuilding: true, rooms, ...overrides,
})

const exam = (overrides: Partial<Exam> = {}): Exam => ({
  id: 'ex1', offeringId: 'off-1', semesterId: 'sem-1', subjectCode: 'IN2101',
  subjectName: 'Data Structures and Algorithms', batchId: 'b1', batchName: 'IT 2024 Batch',
  date: '2099-11-03', startTime: '10:15:00', endTime: '11:45:00',
  startsAt: '2099-11-03T04:45:00Z', endsAt: '2099-11-03T06:15:00Z', durationMinutes: 90,
  venueType: 'COMPUTER_LAB', seatMarginPercent: 0, status: 'SCHEDULED', cancelReason: null,
  seatedStudents: 150, totalSeats: 160, missingIndexNumbers: 0, rooms, createdAt: '2099-10-01T00:00:00Z',
  ...overrides,
})

interface Setup {
  exams?: ExamSummary[]
  options?: ExamOption[]
  missing?: number
}

function setup(user: User, { exams = [summary()], options = [option(), option({ date: '2099-11-04', score: 80 })], missing = 4 }: Setup = {}) {
  storeSession({ ...makeSession(), user })
  return mockFetch(async (url, init) => {
    const { pathname } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/semesters') {
      return paged([{ id: 'sem-1', academicYear: '2026/2027', number: 1, startDate: '2026-11-02', endDate: '2027-02-26', status: 'ACTIVE' }])
    }
    if (pathname === '/api/v1/me/profile') {
      return jsonResponse({ fullName: user.fullName, email: user.email, phoneNumber: null, roles: user.roles, lecturerId: 'lec-k', batchName: null })
    }
    if (pathname === '/api/v1/offerings') {
      return paged([
        { id: 'off-1', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'Data Structures and Algorithms', batchId: 'b1', batchName: 'IT 2024 Batch', expectedStudents: 154 },
        { id: 'off-2', semesterId: 'sem-1', subjectCode: 'IN2111', subjectName: 'Database Management Systems', batchId: 'b1', batchName: 'IT 2024 Batch', expectedStudents: 154 },
      ])
    }
    if (pathname === '/api/v1/allocations') return paged([{ id: 'a1', offeringId: 'off-1', semesterId: 'sem-1', lecturerId: 'lec-k' }])
    if (pathname === '/api/v1/exams' && method === 'GET') return paged(exams)
    if (pathname === '/api/v1/exams/options') {
      return jsonResponse({ offeringId: 'off-1', subjectCode: 'IN2101', batchName: 'IT 2024 Batch', students: 154, missingIndexNumbers: missing, options })
    }
    if (pathname === '/api/v1/exams' && method === 'POST') {
      return jsonResponse({ exam: exam(), unseatedStudents: ['Student A', 'Student B', 'Student C', 'Student D'] }, 201)
    }
    if (pathname === '/api/v1/exams/ex1' && method === 'GET') return jsonResponse(exam())
    if (pathname === '/api/v1/exams/ex1' && method === 'DELETE') {
      return jsonResponse(exam({ status: 'CANCELLED', cancelReason: 'Lab upgrade' }))
    }
    return jsonResponse({}, 404)
  })
}

const bodyOf = (fetchMock: ReturnType<typeof setup>, path: string, method = 'POST') => {
  const call = fetchMock.mock.calls.find(
    ([url, init]) => new URL(String(url), 'http://localhost').pathname === path && (init?.method ?? 'GET') === method,
  )
  return call ? JSON.parse(String(call[1]?.body)) : undefined
}

describe('exam text', () => {
  it('names lengths and rooms', () => {
    expect(lengthLabel(60)).toBe('1 h')
    expect(lengthLabel(90)).toBe('1 h 30 min')
    expect(roomCount('COMPUTER_LAB', 3)).toBe('3 labs')
    expect(roomCount('LECTURE_HALL', 1)).toBe('1 hall')
  })

  it('numbers the semester weeks from the week of the start date', () => {
    const weeks = semesterWeeks({ startDate: '2026-11-02', endDate: '2027-02-26' })
    expect(weeks[0]).toMatchObject({ number: 1, monday: '2026-11-02', friday: '2026-11-06', label: 'Week 1 (2 Nov)' })
    expect(weeks[5].label).toBe('Week 6 (7 Dec)')
    expect(weeks.at(-1)?.monday).toBe('2027-02-22')
  })

  it('shows a scheduled exam that has ended as completed', () => {
    const e = { status: 'SCHEDULED' as const, date: '2026-12-01', endTime: '11:00:00' }
    expect(examState(e, '2026-12-02', '09:00:00')).toBe('COMPLETED')
    expect(examState(e, '2026-12-01', '10:00:00')).toBe('SCHEDULED')
    expect(examState({ ...e, status: 'CANCELLED' }, '2026-11-01', '09:00:00')).toBe('CANCELLED')
  })
})

describe('CA Exams (screen 40)', () => {
  it('lists the exams with their counts and status', async () => {
    setup(lecturer, { exams: [summary(), summary({ id: 'ex2', subjectCode: 'IN2111', date: '2026-10-26', roomCount: 1, seatedStudents: 0 })] })
    renderApp('/exams')

    const table = await screen.findByRole('table', { name: 'CA exams' })
    expect(within(table).getAllByRole('row')).toHaveLength(3)
    expect(within(table).getByText('Scheduled')).toBeInTheDocument()
    expect(within(table).getByText('Completed')).toBeInTheDocument()
    expect(within(table).getByText('3 labs')).toBeInTheDocument()

    const stats = screen.getByRole('region', { name: 'Summary' })
    expect(within(stats).getByText('Upcoming').previousSibling).toHaveTextContent('1')
    expect(within(stats).getByText('Seats allocated').previousSibling).toHaveTextContent('150')
    expect(screen.getByRole('link', { name: /View seating for IN2101/ })).toHaveAttribute('href', '/exams/ex1')
  })

  it('schedules an exam in three steps', async () => {
    const fetchMock = setup(lecturer)
    const user = userEvent.setup()
    renderApp('/exams')

    await user.click(await screen.findByRole('button', { name: '+ Schedule CA exam' }))
    const dialog = await screen.findByRole('dialog', { name: 'Schedule CA exam' })

    // Step 1: only the lecturer's own subjects are offered.
    const subject = await within(dialog).findByRole('combobox', { name: 'Subject and batch' })
    expect(within(subject).getAllByRole('option')).toHaveLength(1)
    await user.click(within(dialog).getByRole('button', { name: '2 h' }))
    expect(within(dialog).getByRole('button', { name: '2 h' })).toHaveAttribute('aria-pressed', 'true')
    await user.click(within(dialog).getByRole('radio', { name: /Lecture halls/ }))
    await user.click(within(dialog).getByRole('radio', { name: /IT labs/ }))
    await user.click(within(dialog).getByRole('button', { name: 'Tue' }))
    await user.click(within(dialog).getByRole('button', { name: 'Find free times' }))

    // Step 2: pick a time; the best one is chosen already.
    expect(await within(dialog).findByText('Best fit')).toBeInTheDocument()
    expect(within(dialog).getByText(/IN2101 · 2 h · IT labs · 154 students/)).toBeInTheDocument()
    const times = within(dialog).getAllByRole('radio')
    expect(times).toHaveLength(2)
    expect(times[0]).toBeChecked()
    expect(bodyOf(fetchMock, '/api/v1/exams/options')).toMatchObject({
      offeringId: 'off-1', durationMinutes: 120, venueType: 'COMPUTER_LAB', days: ['TUESDAY'], seatMarginPercent: 0,
    })
    await user.click(within(dialog).getByRole('button', { name: 'Continue' }))

    // Step 3: the rooms and their index ranges.
    const table = within(dialog).getByRole('table', { name: 'Rooms and index ranges' })
    expect(within(table).getByText('244061I–244120P')).toBeInTheDocument()
    expect(within(table).getByText('160 seats · 150 students · 10 spare')).toBeInTheDocument()
    expect(within(dialog).getByText(/4 students have no index number/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Confirm booking' }))

    const booked = await screen.findByRole('dialog', { name: 'Booked' })
    expect(within(booked).getByRole('link', { name: 'View seating' })).toHaveAttribute('href', '/exams/ex1')
    expect(bodyOf(fetchMock, '/api/v1/exams')).toMatchObject({
      offeringId: 'off-1', durationMinutes: 120, venueType: 'COMPUTER_LAB',
      date: '2099-11-03', startTime: '10:15:00', hallIds: ['lab2', 'lab3', 'ai'],
    })
  })

  it('says when no free time fits', async () => {
    setup(coordinator, { options: [] })
    const user = userEvent.setup()
    renderApp('/exams')

    await user.click(await screen.findByRole('button', { name: '+ Schedule CA exam' }))
    const dialog = await screen.findByRole('dialog', { name: 'Schedule CA exam' })
    // A coordinator may schedule any subject.
    const subject = await within(dialog).findByRole('combobox', { name: 'Subject and batch' })
    expect(within(subject).getAllByRole('option')).toHaveLength(2)
    await user.click(within(dialog).getByRole('button', { name: 'Find free times' }))

    expect(await within(dialog).findByText(/No free time fits/)).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Continue' })).toBeDisabled()
  })
})

describe('CA Exam Details (screen 41)', () => {
  it('shows the seating and cancels the exam with a reason', async () => {
    const fetchMock = setup(lecturer)
    const user = userEvent.setup()
    renderApp('/exams/ex1')

    expect(await screen.findByRole('heading', { level: 1, name: 'CA Exam · IN2101' })).toBeInTheDocument()
    const table = await screen.findByRole('table', { name: 'Seating by room' })
    expect(within(table).getByText('244121Q–244150T')).toBeInTheDocument()
    // Lecturers cannot open hall pages, so rooms are plain text.
    expect(within(table).queryByRole('link')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Download seating list' })).toBeDisabled()

    await user.click(screen.getByRole('button', { name: 'Cancel exam' }))
    const dialog = await screen.findByRole('dialog', { name: 'Cancel CA exam' })
    await user.click(within(dialog).getByRole('button', { name: 'Cancel exam' }))
    expect(within(dialog).getByText('Give a reason. It is shown to the students.')).toBeInTheDocument()

    await user.type(within(dialog).getByRole('textbox', { name: 'Reason' }), 'Lab upgrade')
    await user.click(within(dialog).getByRole('button', { name: 'Cancel exam' }))

    expect(await screen.findByText('The exam is cancelled and its rooms are free again.')).toBeInTheDocument()
    expect(screen.getByText('Cancelled: Lab upgrade')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Move exam' })).not.toBeInTheDocument()
    const call = fetchMock.mock.calls.find(([, init]) => init?.method === 'DELETE')
    expect(String(call?.[0])).toContain('reason=Lab+upgrade')
  })

  it('lets a hall manager see the seating and open the halls, but not change the exam', async () => {
    setup(manager)
    renderApp('/exams/ex1')

    const table = await screen.findByRole('table', { name: 'Seating by room' })
    expect(within(table).getByRole('link', { name: 'LAB2' })).toHaveAttribute('href', '/halls/lab2')
    expect(screen.queryByRole('button', { name: 'Move exam' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel exam' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: '← CA Exams' })).not.toBeInTheDocument()
  })
})
