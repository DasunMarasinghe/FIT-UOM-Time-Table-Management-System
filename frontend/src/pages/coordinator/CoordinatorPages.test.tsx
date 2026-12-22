import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  jsonResponse,
  makeSession,
  mockFetch,
  renderApp,
  storeSession,
  testUser,
} from '../../test/helpers'
import type { User } from '../../services/authService'
import type { Allocation as SemesterAllocation, ClassOccurrence } from '../../services/allocationService'
import type {
  ClashFixes,
  CoordinatorDashboard,
  Offering,
  Semester,
  Session,
  TimetableProblem,
  UnscheduledOffering,
} from '../../services/timetableService'

// Dashboard, and Figma screens 03/03A (Semester Timetable Builder), 08 (Unallocated Sessions)
// and 31 (Clash Resolution).

const coordinator: User = {
  id: 'coord-1',
  email: 'coordinator@uom.example',
  fullName: 'Timetable Coordinator',
  roles: ['Coordinator'],
}

const semester: Semester = {
  id: 'sem-1',
  academicYear: '2026/2027',
  number: 1,
  startDate: '2026-11-02',
  endDate: '2027-02-26',
  status: 'ACTIVE',
}

const offerings: Offering[] = [
  {
    id: 'off-in2101', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'Data Structures',
    batchId: 'batch-it', batchName: 'IT 2024 Batch', expectedStudents: 110,
  },
  {
    id: 'off-in2111', semesterId: 'sem-1', subjectCode: 'IN2111', subjectName: 'Databases',
    batchId: 'batch-it', batchName: 'IT 2024 Batch', expectedStudents: 110,
  },
  {
    id: 'off-se', semesterId: 'sem-1', subjectCode: 'SE2101', subjectName: 'Software Engineering',
    batchId: 'batch-se', batchName: 'SE 2024 Batch', expectedStudents: 90,
  },
]

const halls = [
  { id: 'hall-l1', name: 'Lecture Hall 01', buildingName: 'Main', capacity: 120, hallType: 'LECTURE_HALL' },
  { id: 'hall-l2', name: 'Lecture Hall 02', buildingName: 'Main', capacity: 150, hallType: 'LECTURE_HALL' },
]

const lecturers = [
  { id: 'lec-perera', title: 'Dr.', fullName: 'Nadeesha Perera', departmentCode: 'IT' },
  { id: 'lec-fernando', title: 'Ms.', fullName: 'Ishara Fernando', departmentCode: 'IT' },
]

function makeSessionRow(overrides: Partial<Session> = {}): Session {
  return {
    id: 'session-1', offeringId: 'off-in2101', semesterId: 'sem-1', subjectCode: 'IN2101',
    subjectName: 'Data Structures', batchId: 'batch-it', batchName: 'IT 2024 Batch',
    lecturerId: 'lec-perera', lecturerName: 'Dr. Nadeesha Perera', hallId: 'hall-l1',
    hallName: 'Lecture Hall 01', dayOfWeek: 'MONDAY', startTime: '08:15:00', endTime: '10:15:00',
    sessionType: 'LECTURE', recurrence: 'WEEKLY', onceDate: null, isOnline: false,
    groupNumber: null, classCount: 14, source: 'TIMETABLE', roomCount: 1, examId: null, ...overrides,
  }
}

function makeClass(overrides: Partial<ClassOccurrence> = {}): ClassOccurrence {
  return {
    id: 'occ-1', sessionId: 'session-1', date: '2026-12-14', startTime: '08:15:00', endTime: '10:15:00',
    subjectCode: 'IN2101', sessionType: 'LECTURE', batchId: 'batch-it', batchName: 'IT 2024 Batch',
    groupNumber: null, lecturerName: 'Dr. Nadeesha Perera', hallName: 'Lecture Hall 01', isOnline: false,
    status: 'SCHEDULED', ...overrides,
  }
}

/** Classes of session-1 after "today" (10 Dec 2026), one cancelled, plus another session's class. */
const classes = [
  makeClass(),
  makeClass({ id: 'occ-2', date: '2026-12-21' }),
  makeClass({ id: 'occ-3', date: '2026-12-28', status: 'CANCELLED' }),
  makeClass({ id: 'occ-other', sessionId: 's-other', date: '2026-12-15', subjectCode: 'IN2111' }),
]

const paged = <T,>(items: T[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

const clashBody = {
  status: 409, title: 'Timetable clash', code: 'HALL_CLASH',
  detail: 'Lecture Hall 01 is booked for IN2111.',
  clashes: [
    { code: 'HALL_CLASH', message: 'Lecture Hall 01 is booked for IN2111, Mon 14 Dec.', date: '2026-12-14' },
    { code: 'HALL_CLASH', message: 'Lecture Hall 01 is booked for IN2111, Mon 21 Dec.', date: '2026-12-21' },
  ],
  warnings: [],
}

interface Api {
  user?: User
  sessions?: Session[]
  createStatus?: 201 | 400 | 409
  /** The clash check finds a clash. */
  checkClash?: boolean
  /** Rescheduling a class clashes. */
  moveStatus?: 200 | 409
  problems?: TimetableProblem[]
  fixes?: ClashFixes
  unscheduled?: UnscheduledOffering[]
  /** The semester's allocations (screen 08); per-subject lecturers come from a fixed list. */
  semesterAllocations?: SemesterAllocation[]
  dashboard?: CoordinatorDashboard
}

/** Signs in and answers the timetable API calls from an in-memory store. */
function setup({
  user = coordinator,
  sessions = [],
  createStatus = 201,
  checkClash = false,
  moveStatus = 200,
  problems = [],
  fixes,
  unscheduled = [],
  semesterAllocations = [],
  dashboard,
}: Api = {}) {
  storeSession({ ...makeSession(), user })
  const store = [...sessions]

  const fetchMock = mockFetch(async (url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    const body = init?.body ? JSON.parse(String(init.body)) : null

    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/semesters') return paged([semester])
    if (pathname === '/api/v1/offerings') return paged(offerings)
    if (pathname === '/api/v1/halls') return paged(halls)
    if (pathname === '/api/v1/lecturers') return paged(lecturers)
    if (pathname === '/api/v1/allocations') {
      if (searchParams.has('semesterId')) return paged(semesterAllocations)
      return paged([
        { lecturerId: 'lec-perera', lecturerName: 'Dr. Nadeesha Perera', role: 'MAIN' },
        { lecturerId: 'lec-fernando', lecturerName: 'Ms. Ishara Fernando', role: 'ASSISTANT' },
      ])
    }
    if (pathname === '/api/v1/sessions' && method === 'GET') {
      const matches = (s: Session) =>
        (['batchId', 'lecturerId', 'hallId'] as const).every(
          (key) => !searchParams.has(key) || s[key] === searchParams.get(key),
        )
      return paged(store.filter(matches))
    }
    if (pathname === '/api/v1/sessions/validate') {
      return jsonResponse(
        checkClash
          ? { hasHardClashes: true, classCount: 14, hardClashes: clashBody.clashes, warnings: [] }
          : {
              hasHardClashes: false, classCount: 14, hardClashes: [],
              warnings: [{ code: 'HALL_CLOSED', message: 'Lecture Hall 01 is closed then.', date: '2026-12-14' }],
            },
      )
    }
    if (pathname === '/api/v1/sessions' && method === 'POST') {
      if (createStatus === 409) return jsonResponse(clashBody, 409)
      if (createStatus === 400) {
        return jsonResponse({
          status: 400, title: 'Validation failed', code: 'VALIDATION',
          errors: { StartTime: ['A session cannot start before 08:15.'] },
        }, 400)
      }
      const created = makeSessionRow({ ...body, id: 'session-new', subjectCode: 'IN2111', hallName: 'Lecture Hall 02' })
      store.push(created)
      return jsonResponse({ session: created, warnings: [] }, 201)
    }
    if (pathname.startsWith('/api/v1/sessions/') && method === 'PUT') {
      const old = store.find((s) => pathname.endsWith(s.id))
      return jsonResponse({ session: makeSessionRow({ ...old, ...body }), warnings: [] })
    }
    if (pathname.startsWith('/api/v1/sessions/') && method === 'DELETE') {
      const index = store.findIndex((s) => pathname.endsWith(s.id))
      if (index >= 0) store.splice(index, 1)
      return new Response(null, { status: 204 })
    }
    if (pathname === '/api/v1/free-slots') {
      return jsonResponse([
        {
          dayOfWeek: 'WEDNESDAY', startTime: '13:15:00', endTime: '15:15:00', firstDate: '2026-12-16',
          dateCount: 10, score: 80, reasons: ['Right after CM2111'], hallId: 'hall-l2',
          hallName: 'Lecture Hall 02', spareSeats: 40,
        },
      ])
    }
    if (pathname === '/api/v1/occurrences') {
      const from = searchParams.get('from')!
      const to = searchParams.get('to')!
      return jsonResponse(classes.filter((c) => c.date >= from && c.date <= to))
    }
    if (pathname.startsWith('/api/v1/occurrences/') && pathname.endsWith('/reschedule')) {
      if (moveStatus === 409) return jsonResponse({ ...clashBody, suggestions: [] }, 409)
      return jsonResponse({ change: {}, warnings: [] })
    }
    if (pathname.startsWith('/api/v1/occurrences/') && pathname.endsWith('/relocate')) {
      return jsonResponse({ change: {}, warnings: [] })
    }
    if (pathname.startsWith('/api/v1/occurrences/') && pathname.endsWith('/cancel')) {
      return jsonResponse({ change: {}, warnings: [] })
    }
    if (pathname === '/api/v1/clashes') return jsonResponse(problems)
    if (pathname.startsWith('/api/v1/clashes/') && fixes) return jsonResponse(fixes)
    if (pathname === '/api/v1/offerings/unallocated') return paged(unscheduled)
    if (pathname === '/api/v1/dashboard/coordinator') {
      return dashboard
        ? jsonResponse(dashboard)
        : jsonResponse({ code: 'NO_ACTIVE_SEMESTER', detail: 'No semester is ACTIVE.' }, 404)
    }
    return jsonResponse({}, 404)
  })

  return { fetchMock, store }
}

function calls(fetchMock: ReturnType<typeof mockFetch>, path: string, method: string) {
  return fetchMock.mock.calls.filter(
    ([url, init]) =>
      new URL(String(url), 'http://localhost').pathname === path && (init?.method ?? 'GET') === method,
  )
}

const bodyOf = (call: unknown[]) => JSON.parse(String((call[1] as RequestInit).body))

/** The grid cell at a start time ("08:15") and weekday (0 = Monday). */
async function cellAt(time: string, day: number) {
  const table = await screen.findByRole('table', { name: 'Weekly schedule' })
  const row = within(table).getByRole('rowheader', { name: time }).closest('tr')!
  return within(row).getAllByRole('cell')[day]
}

/** Opens "Session details" for the first grid cell whose name starts with the text. */
async function openDetails(user: ReturnType<typeof userEvent.setup>, name: string) {
  await user.click(await screen.findByRole('button', { name: new RegExp(`^${name}`) }))
  return screen.getByRole('dialog', { name: 'Session details' })
}

afterEach(() => {
  vi.useRealTimers()
})

/** "Today" in Sri Lanka is 10 Dec 2026, so the classes from 14 Dec on are still to come. */
function fixToday() {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date('2026-12-10T04:00:00Z'))
}

describe('Coordinator dashboard', () => {
  it('shows the semester numbers and the coordinator menu', async () => {
    setup({
      dashboard: {
        semesterId: 'sem-1', academicYear: '2026/2027', number: 1, status: 'ACTIVE', sessions: 12,
        weekStart: '2026-12-07', classesThisWeek: 31, classesToday: 6, cancelledThisWeek: 2,
        movedThisWeek: 1, offeringsNotScheduled: 3, offeringsPartlyScheduled: 4,
        blockingProblems: 1, warningProblems: 5,
      },
    })
    renderApp('/dashboard')

    expect(await screen.findByRole('heading', { name: 'Coordinator Dashboard' })).toBeInTheDocument()
    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('31')).toBeInTheDocument()
    expect(within(summary).getByText('Classes in the week of 7 Dec 2026')).toBeInTheDocument()
    expect(within(summary).getByText('Blocking problems')).toBeInTheDocument()
    expect(screen.getByText('2026/2027 · Semester 1')).toBeInTheDocument()

    // The Figma names (screens 03, 31 and 08).
    const nav = screen.getByRole('navigation')
    expect(within(nav).getByRole('link', { name: /Semester Timetable Builder/ })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: /Clash Resolution/ })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: /Unallocated Sessions/ })).toBeInTheDocument()
  })

  it('explains when no semester is active', async () => {
    setup()
    renderApp('/dashboard')

    expect(await screen.findByRole('alert')).toHaveTextContent('No semester is active yet')
  })
})

describe('Semester Timetable Builder (screen 03)', () => {
  it('puts each session in its day and start-time cell', async () => {
    setup({
      sessions: [
        makeSessionRow(),
        makeSessionRow({ id: 's-g1', subjectCode: 'IN2111', offeringId: 'off-in2111', groupNumber: 1 }),
        makeSessionRow({
          id: 's2', subjectCode: 'IN2111', dayOfWeek: 'WEDNESDAY', startTime: '10:30:00', endTime: '12:30:00',
          sessionType: 'LAB', groupNumber: 2, recurrence: 'ODD_WEEKS',
        }),
      ],
    })
    renderApp('/coordinator/timetable')

    expect(await screen.findByRole('heading', { name: 'Semester Timetable Builder' })).toBeInTheDocument()
    const monday = await cellAt('08:15', 0)
    // Two classes at the same time stack in one cell.
    expect(within(monday).getAllByRole('button')).toHaveLength(2)
    expect(within(monday).getByRole('button', { name: /^IN2101, Monday 08:15–10:15, Lecture Hall 01, Dr. Nadeesha Perera$/ })).toBeInTheDocument()
    expect(within(monday).getByRole('button', { name: /^IN2111 G1,/ })).toBeInTheDocument()

    const wednesday = await cellAt('10:30', 2)
    expect(within(wednesday).getByText('IN2111 G2')).toBeInTheDocument()
    expect(within(wednesday).getByText('Lab · Odd weeks')).toBeInTheDocument()
    expect(within(await cellAt('08:15', 1)).queryByRole('button')).not.toBeInTheDocument()

    expect(screen.getByText('Showing timetable for selected batch')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'View unallocated sessions' })).toHaveAttribute(
      'href',
      '/coordinator/unscheduled?semesterId=sem-1',
    )
  })

  it('adds a session: check, then save, then "Session saved"', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    expect(await screen.findByText('No sessions in this week yet.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Add Session' }))
    const dialog = screen.getByRole('dialog', { name: 'Add Timetable Session' })
    await user.selectOptions(within(dialog).getByLabelText('Subject / Batch'), 'off-in2111')
    await waitFor(() => expect(within(dialog).getByLabelText('Lecturer')).toHaveValue('lec-perera'))
    await user.selectOptions(within(dialog).getByLabelText('Hall'), 'hall-l2')
    await user.selectOptions(within(dialog).getByLabelText('Day'), 'TUESDAY')
    await user.click(within(dialog).getByRole('button', { name: 'Check session' }))

    // Checking saves nothing.
    expect(await screen.findByRole('dialog', { name: 'Session validation passed' })).toHaveAccessibleDescription(
      /all pass\. Saving creates 14 classes\./,
    )
    expect(within(dialog).getByText(/Lecture Hall 01 is closed then/)).toBeInTheDocument()
    expect(calls(fetchMock, '/api/v1/sessions', 'POST')).toHaveLength(0)

    await user.click(within(dialog).getByRole('button', { name: 'Save session' }))
    expect(await screen.findByRole('dialog', { name: 'Session saved' })).toHaveAccessibleDescription(
      'IN2111 now runs on Tuesdays 08:15–10:15: 14 classes. Affected users are notified.',
    )
    expect(bodyOf(calls(fetchMock, '/api/v1/sessions', 'POST')[0])).toMatchObject({
      offeringId: 'off-in2111', lecturerId: 'lec-perera', hallId: 'hall-l2', dayOfWeek: 'TUESDAY',
      startTime: '08:15:00', endTime: '10:15:00', sessionType: 'LECTURE', recurrence: 'WEEKLY',
      onceDate: null, groupNumber: null,
    })

    await user.click(within(dialog).getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(within(await cellAt('08:15', 1)).getByRole('button', { name: /^IN2111/ })).toBeInTheDocument()
  })

  it('stops at a clash, goes back with the values kept, and finds another slot', async () => {
    setup({ checkClash: true })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add Session' }))
    const dialog = screen.getByRole('dialog', { name: 'Add Timetable Session' })
    await user.selectOptions(within(dialog).getByLabelText('Hall'), 'hall-l1')
    await user.click(within(dialog).getByRole('button', { name: 'Check session' }))

    expect(await screen.findByRole('dialog', { name: 'Session cannot be saved' })).toHaveAccessibleDescription(
      'Lecture Hall 01 is booked for IN2111, Mon 14 Dec. Choose another free slot; invalid sessions cannot be saved.',
    )
    expect(within(within(dialog).getByRole('alert')).getAllByRole('listitem')).toHaveLength(2)

    await user.click(within(dialog).getByRole('button', { name: 'Back to session' }))
    expect(within(dialog).getByLabelText('Hall')).toHaveValue('hall-l1')

    await user.click(within(dialog).getByRole('button', { name: 'Check session' }))
    await user.click(await within(dialog).findByRole('button', { name: 'Find another slot' }))
    expect(await screen.findByRole('dialog', { name: 'Add Timetable Session' })).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Use this time' }))

    expect(within(dialog).getByLabelText('Day')).toHaveValue('WEDNESDAY')
    expect(within(dialog).getByLabelText('Starts')).toHaveValue('13:15')
    expect(within(dialog).getByLabelText('Ends')).toHaveValue('15:15')
    expect(within(dialog).getByLabelText('Hall')).toHaveValue('hall-l2')
  })

  it('shows a clash found only when saving', async () => {
    setup({ createStatus: 409 })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add Session' }))
    await user.click(screen.getByRole('button', { name: 'Check session' }))
    await user.click(await screen.findByRole('button', { name: 'Save session' }))

    expect(await screen.findByRole('dialog', { name: 'Session cannot be saved' })).toHaveAccessibleDescription(
      /^Lecture Hall 01 is booked for IN2111\./,
    )
  })

  it('shows a field error next to its field', async () => {
    setup({ createStatus: 400 })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add Session' }))
    await user.click(screen.getByRole('button', { name: 'Check session' }))
    await user.click(await screen.findByRole('button', { name: 'Save session' }))

    const dialog = await screen.findByRole('dialog', { name: 'Add Timetable Session' })
    expect(within(dialog).getByLabelText('Starts')).toHaveAccessibleDescription('A session cannot start before 08:15.')
    expect(within(dialog).getByRole('alert')).toHaveTextContent('Check the highlighted fields.')
  })

  it('lets an admin in', async () => {
    setup({ user: testUser })
    renderApp('/coordinator/timetable')
    expect(await screen.findByRole('heading', { name: 'Semester Timetable Builder' })).toBeInTheDocument()
  })

  // Sessions of two batches: Dr. Perera teaches both, Ms. Fernando one, in two halls.
  const mixedWeek = () => [
    makeSessionRow(),
    makeSessionRow({
      id: 's-se', offeringId: 'off-se', subjectCode: 'SE2101', batchId: 'batch-se', batchName: 'SE 2024 Batch',
      dayOfWeek: 'THURSDAY', startTime: '13:15:00', endTime: '14:15:00', recurrence: 'ODD_WEEKS',
      hallId: 'hall-l2', hallName: 'Lecture Hall 02',
    }),
    makeSessionRow({
      id: 's-fernando', subjectCode: 'IN2111', lecturerId: 'lec-fernando', lecturerName: 'Ms. Ishara Fernando',
      dayOfWeek: 'FRIDAY', hallId: 'hall-l2', hallName: 'Lecture Hall 02',
    }),
  ]

  it("shows one lecturer's week across batches", async () => {
    const { fetchMock } = setup({ sessions: mixedWeek() })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await screen.findByRole('table', { name: 'Weekly schedule' })
    await user.selectOptions(screen.getByLabelText('View by'), 'lecturer')
    expect(screen.getByLabelText('Lecturer')).toHaveValue('lec-fernando')
    await user.selectOptions(screen.getByLabelText('Lecturer'), 'lec-perera')

    const thursday = await cellAt('13:15', 3)
    expect(within(thursday).getByRole('button', { name: /^SE2101, Thursday 13:15–14:15, Lecture Hall 02, SE 2024 Batch, Odd weeks$/ })).toBeInTheDocument()
    expect(within(await cellAt('08:15', 0)).getByText('IT 2024 Batch')).toBeInTheDocument()
    expect(within(await cellAt('08:15', 4)).queryByRole('button')).not.toBeInTheDocument()
    // 2 hours every week, plus 1 hour in odd weeks only.
    expect(screen.getByText('2 sessions · 2.5 hours in a normal week')).toBeInTheDocument()
    expect(screen.getByText('Showing timetable for selected lecturer')).toBeInTheDocument()

    // New sessions are added from a batch's week, where its subjects are known.
    expect(screen.queryByRole('button', { name: 'Add Session' })).not.toBeInTheDocument()
    const query = new URL(String(calls(fetchMock, '/api/v1/sessions', 'GET').at(-1)![0]), 'http://localhost').searchParams
    expect(query.get('lecturerId')).toBe('lec-perera')
    expect(query.has('batchId')).toBe(false)
  })

  it("opens a session from a hall's week and edits it", async () => {
    const { fetchMock } = setup({ sessions: mixedWeek() })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable?view=hall&hallId=hall-l2')

    const details = await openDetails(user, 'IN2111')
    expect(details).toHaveAccessibleDescription(
      'IN2111 · IT 2024 Batch · Ms. Ishara Fernando · Lecture Hall 02. Friday 08:15–10:15 · Every week · Lecture · 14 classes.',
    )
    await user.click(within(details).getByRole('button', { name: 'Edit session' }))

    const dialog = screen.getByRole('dialog', { name: 'Edit Timetable Session' })
    expect(within(dialog).getByLabelText('Subject / Batch')).toBeDisabled()
    await user.selectOptions(within(dialog).getByLabelText('Hall'), 'hall-l1')
    await user.click(within(dialog).getByRole('button', { name: 'Check session' }))
    expect(await within(dialog).findByText(/Saving updates the session to 14 classes/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Save session' }))

    expect(await screen.findByRole('dialog', { name: 'Session saved' })).toHaveAccessibleDescription(/^IN2111 now runs on Fridays/)
    expect(bodyOf(calls(fetchMock, '/api/v1/sessions/s-fernando', 'PUT')[0])).toMatchObject({
      hallId: 'hall-l1', lecturerId: 'lec-fernando',
    })
  })

  it('deletes a session after asking', async () => {
    const { fetchMock } = setup({ sessions: [makeSessionRow()] })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    const details = await openDetails(user, 'IN2101')
    await user.click(within(details).getByRole('button', { name: 'Delete session' }))
    const confirm = screen.getByRole('dialog', { name: 'Delete timetable session?' })
    expect(confirm).toHaveAccessibleDescription(/This is different from cancelling one class\.$/)
    await user.click(within(confirm).getByRole('button', { name: 'Delete session' }))

    const deleted = await screen.findByRole('dialog', { name: 'Session deleted' })
    expect(calls(fetchMock, '/api/v1/sessions/session-1', 'DELETE')).toHaveLength(1)
    await user.click(within(deleted).getByRole('button', { name: 'Close' }))
    expect(await screen.findByText('No sessions in this week yet.')).toBeInTheDocument()
  })

  it('keeps a closed semester read-only', async () => {
    setup({ sessions: [makeSessionRow()] })
    const user = userEvent.setup()
    const closed = { ...semester, status: 'CLOSED' }
    mockFetch(async (url) => {
      const { pathname } = new URL(url, 'http://localhost')
      if (pathname === '/api/auth/me') return jsonResponse(coordinator)
      if (pathname === '/api/v1/semesters') return paged([closed])
      if (pathname === '/api/v1/offerings') return paged(offerings)
      if (pathname === '/api/v1/halls') return paged(halls)
      if (pathname === '/api/v1/lecturers') return paged(lecturers)
      if (pathname === '/api/v1/sessions') return paged([makeSessionRow()])
      return jsonResponse({}, 404)
    })
    renderApp('/coordinator/timetable')

    const details = await openDetails(user, 'IN2101')
    expect(within(details).getAllByRole('button')).toHaveLength(1)
    expect(within(details).getByRole('button', { name: 'Close' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add Session' })).not.toBeInTheDocument()
  })

  it('shows a CA exam as one block with its rooms, and sends changes to the CA Exams page', async () => {
    const { fetchMock } = setup({
      sessions: [
        makeSessionRow(),
        makeSessionRow({
          id: 'exam-session', dayOfWeek: 'THURSDAY', startTime: '09:00:00', endTime: '10:30:00',
          sessionType: 'LAB', recurrence: 'ONCE', onceDate: '2026-12-17', hallName: 'Computer Lab 01',
          source: 'EXAM', roomCount: 3, examId: 'exam-1', classCount: 1,
        }),
      ],
    })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    const thursday = await cellAt('09:00', 3)
    const block = within(thursday).getByRole('button', { name: /^IN2101,/ })
    expect(within(thursday).getAllByRole('button')).toHaveLength(1)
    expect(block).toHaveAccessibleName(
      'IN2101, Thursday 09:00–10:30, Computer Lab 01, Dr. Nadeesha Perera, CA exam, 3 rooms',
    )
    expect(within(block).getByText('CA exam · 3 rooms')).toBeInTheDocument()
    // An ordinary class keeps its usual look.
    expect(within(await cellAt('08:15', 0)).getByRole('button')).not.toHaveClass('coord-grid-cell-exam')

    await user.click(block)
    const details = screen.getByRole('dialog', { name: 'CA exam details' })
    expect(details).toHaveAccessibleDescription(
      'CA exam: IN2101 · IT 2024 Batch · Dr. Nadeesha Perera · 3 rooms. ' +
        'Thursday 09:00–10:30 · Once on 17 Dec 2026 · Lab · 1 class. Move or cancel it on the CA Exams page.',
    )
    expect(within(details).getByRole('link', { name: 'Open CA exam' })).toHaveAttribute('href', '/exams/exam-1')
    // Editing, moving or deleting one room from here would break the exam.
    expect(within(details).getAllByRole('button')).toHaveLength(1)
    expect(within(details).getByRole('button', { name: 'Close' })).toBeInTheDocument()
    expect(calls(fetchMock, '/api/v1/sessions/exam-session', 'DELETE')).toHaveLength(0)
  })
})

describe('Changing one class from the builder', () => {
  it('reschedules one coming class', async () => {
    fixToday()
    const { fetchMock } = setup({ sessions: [makeSessionRow()] })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(within(await openDetails(user, 'IN2101')).getByRole('button', { name: 'Reschedule' }))
    const dialog = screen.getByRole('dialog', { name: 'Reschedule a class' })

    // Only this session's coming classes that are not cancelled.
    const classSelect = within(dialog).getByLabelText('Class')
    await waitFor(() => expect(within(classSelect).getAllByRole('option')).toHaveLength(2))
    expect(classSelect).toHaveValue('occ-1')
    expect(within(dialog).getByLabelText('New date')).toHaveValue('2026-12-14')

    fireEvent.change(within(dialog).getByLabelText('New date'), { target: { value: '2026-12-16' } })
    fireEvent.change(within(dialog).getByLabelText('Starts'), { target: { value: '10:30' } })
    fireEvent.change(within(dialog).getByLabelText('Ends'), { target: { value: '12:30' } })
    await user.click(within(dialog).getByRole('button', { name: 'Reschedule class' }))
    // The reason is required.
    expect(within(dialog).getByLabelText('Reason')).toHaveAccessibleDescription('Give a reason; students will see it.')
    expect(calls(fetchMock, '/api/v1/occurrences/occ-1/reschedule', 'POST')).toHaveLength(0)

    await user.type(within(dialog).getByLabelText('Reason'), 'Lecturer at a conference')
    await user.click(within(dialog).getByRole('button', { name: 'Reschedule class' }))

    expect(await screen.findByRole('status')).toHaveTextContent(
      'Moved IN2101 from 14 Dec 2026 08:15 to 16 Dec 2026 10:30–12:30. IT 2024 Batch and the lecturer were told.',
    )
    expect(bodyOf(calls(fetchMock, '/api/v1/occurrences/occ-1/reschedule', 'POST')[0])).toEqual({
      date: '2026-12-16', startTime: '10:30:00', endTime: '12:30:00', reason: 'Lecturer at a conference',
    })
  })

  it('shows every clash when a class cannot move', async () => {
    fixToday()
    setup({ sessions: [makeSessionRow()], moveStatus: 409 })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(within(await openDetails(user, 'IN2101')).getByRole('button', { name: 'Reschedule' }))
    const dialog = screen.getByRole('dialog', { name: 'Reschedule a class' })
    await waitFor(() => expect(within(dialog).getByLabelText('Class')).toHaveValue('occ-1'))
    await user.type(within(dialog).getByLabelText('Reason'), 'Exam')
    await user.click(within(dialog).getByRole('button', { name: 'Reschedule class' }))

    const alert = await within(dialog).findByRole('alert')
    expect(alert).toHaveTextContent('Lecture Hall 01 is booked for IN2111.')
    expect(within(alert).getAllByRole('listitem')).toHaveLength(2)
  })

  it('relocates one class to another hall', async () => {
    fixToday()
    const { fetchMock } = setup({ sessions: [makeSessionRow()] })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(within(await openDetails(user, 'IN2101')).getByRole('button', { name: 'Relocate' }))
    const dialog = screen.getByRole('dialog', { name: 'Relocate a class' })
    await waitFor(() => expect(within(dialog).getByLabelText('Class')).toHaveValue('occ-1'))
    await user.selectOptions(within(dialog).getByLabelText('Class'), 'occ-2')
    // The session's own hall is not offered.
    expect(within(within(dialog).getByLabelText('New hall')).queryByRole('option', { name: /Lecture Hall 01/ })).not.toBeInTheDocument()
    await user.selectOptions(within(dialog).getByLabelText('New hall'), 'hall-l2')
    await user.type(within(dialog).getByLabelText('Reason'), 'Projector repair')
    await user.click(within(dialog).getByRole('button', { name: 'Relocate class' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Moved IN2101 on 21 Dec 2026 to Lecture Hall 02.')
    expect(bodyOf(calls(fetchMock, '/api/v1/occurrences/occ-2/relocate', 'POST')[0])).toEqual({
      hallId: 'hall-l2', reason: 'Projector repair',
    })
  })

  it("cancels one of the session's classes", async () => {
    fixToday()
    const { fetchMock } = setup({ sessions: [makeSessionRow()] })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(within(await openDetails(user, 'IN2101')).getByRole('button', { name: 'Cancel session' }))
    const dialog = screen.getByRole('dialog', { name: 'Cancel session' })
    expect(within(dialog).queryByLabelText('Date')).not.toBeInTheDocument()
    await waitFor(() => expect(within(within(dialog).getByLabelText('Class')).getAllByRole('option')).toHaveLength(2))
    await user.selectOptions(within(dialog).getByLabelText('Class'), 'occ-2')
    await user.type(within(dialog).getByLabelText('Reason'), 'Public holiday')
    await user.click(within(dialog).getByRole('button', { name: 'Confirm cancellation' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Cancelled IN2101 on 21 Dec 2026 at 08:15.')
    expect(bodyOf(calls(fetchMock, '/api/v1/occurrences/occ-2/cancel', 'POST')[0])).toEqual({ reason: 'Public holiday' })
  })
})

describe('Clash Resolution (screen 31)', () => {
  const problem: TimetableProblem = {
    id: 'session-1-HALL_TOO_SMALL', code: 'HALL_TOO_SMALL', severity: 'WARNING',
    message: 'Lecture Hall 01 seats 100, but 110 students are expected.', sessionId: 'session-1',
    subjectCode: 'IN2101', batchName: 'IT 2024 Batch', groupNumber: null,
    lecturerName: 'Dr. Nadeesha Perera', hallName: 'Lecture Hall 01', dayOfWeek: 'MONDAY',
    startTime: '08:15:00', endTime: '10:15:00', dates: ['2026-12-14', '2026-12-21'], affectsEveryDate: true,
  }

  const update = {
    offeringId: 'off-in2101', lecturerId: 'lec-perera', hallId: 'hall-l2', dayOfWeek: 'MONDAY' as const,
    startTime: '08:15:00', endTime: '10:15:00', sessionType: 'LECTURE' as const,
    recurrence: 'WEEKLY' as const, onceDate: null, isOnline: false, groupNumber: null,
  }

  it('counts blocked sessions, warnings and classes, and names the right action', async () => {
    setup({
      problems: [
        problem,
        {
          ...problem, id: 's2-LECTURER_CLASH', code: 'LECTURER_CLASH', severity: 'BLOCKING', sessionId: 's2',
          subjectCode: 'IN2111', message: 'Dr. Nadeesha Perera already teaches IN2101 then.',
          affectsEveryDate: false, dates: ['2026-12-16'],
        },
      ],
    })
    renderApp('/coordinator/problems')

    expect(await screen.findByRole('heading', { name: 'Clash Resolution' })).toBeInTheDocument()
    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Blocked sessions').previousSibling).toHaveTextContent('1')
    expect(within(summary).getByText('Warnings').previousSibling).toHaveTextContent('1')
    expect(within(summary).getByText('Classes affected').previousSibling).toHaveTextContent('3')

    const table = screen.getByRole('table', { name: 'Timetable problems' })
    expect(within(table).getByRole('button', { name: 'Find suitable hall: IN2101 Hall too small' })).toBeInTheDocument()
    expect(within(table).getByRole('button', { name: 'Choose another slot: IN2111 Lecturer clash' })).toBeInTheDocument()
    expect(within(table).getByText(/Every class \(2\)/)).toBeInTheDocument()
    expect(screen.getByText(/^Validation: batch · lecturer/)).toBeInTheDocument()
  })

  it('applies a whole-session fix and reloads the list', async () => {
    const { fetchMock } = setup({
      problems: [problem],
      fixes: {
        problem, note: null,
        fixes: [{
          rank: 1, kind: 'OTHER_HALL', description: 'Move to Lecture Hall 02 at the same time',
          hallId: 'hall-l2', hallName: 'Lecture Hall 02', dayOfWeek: 'MONDAY', startTime: '08:15:00',
          endTime: '10:15:00', date: null, occurrenceId: null, applyNow: true, reasons: ['150 seats'],
          sessionUpdate: update,
        }],
      },
    })
    const user = userEvent.setup()
    renderApp('/coordinator/problems')

    const table = await screen.findByRole('table', { name: 'Timetable problems' })
    expect(within(table).getByText('Hall too small')).toBeInTheDocument()

    await user.click(within(table).getByRole('button', { name: /^Find suitable hall/ }))
    expect(within(table).getByRole('button', { name: /^Hide fixes/ })).toHaveAttribute('aria-expanded', 'true')
    await user.click(await screen.findByRole('button', { name: 'Apply to the session' }))

    expect(await screen.findByText(/Applied: Move to Lecture Hall 02/)).toBeInTheDocument()
    expect(bodyOf(calls(fetchMock, '/api/v1/sessions/session-1', 'PUT')[0])).toEqual(update)
    expect(calls(fetchMock, '/api/v1/clashes', 'GET').length).toBeGreaterThan(1)
  })

  it('moves one class with the reason students will see', async () => {
    const partial = { ...problem, code: 'MAINTENANCE', affectsEveryDate: false, dates: ['2026-12-14'] }
    const { fetchMock } = setup({
      problems: [partial],
      fixes: {
        problem: partial, note: null,
        fixes: [{
          rank: 1, kind: 'ONE_CLASS', description: 'Move the Mon 14 Dec class to Lecture Hall 02, same time',
          hallId: 'hall-l2', hallName: 'Lecture Hall 02', dayOfWeek: 'MONDAY', startTime: '08:15:00',
          endTime: '10:15:00', date: '2026-12-14', occurrenceId: 'occ-9', applyNow: false, reasons: [],
          sessionUpdate: null,
        }],
      },
    })
    const user = userEvent.setup()
    renderApp('/coordinator/problems')

    await user.click(await screen.findByRole('button', { name: 'Find suitable hall: IN2101 Maintenance' }))
    const reason = await screen.findByLabelText('Reason (students will see it)')
    await user.clear(reason)
    await user.type(reason, 'Projector repair in Hall 01')
    await user.click(screen.getByRole('button', { name: 'Move this class' }))

    await screen.findByText(/Applied: Move the Mon 14 Dec class/)
    expect(bodyOf(calls(fetchMock, '/api/v1/occurrences/occ-9/reschedule', 'POST')[0])).toEqual({
      date: '2026-12-14', startTime: '08:15:00', endTime: '10:15:00', hallId: 'hall-l2',
      reason: 'Projector repair in Hall 01',
    })
  })

  it('says when the semester has no problems', async () => {
    setup()
    renderApp('/coordinator/problems')
    expect(await screen.findByText("No problems in this semester's timetable.")).toBeInTheDocument()
  })
})

describe('Unallocated Sessions (screen 08)', () => {
  // IN2101 has a lecturer but missing hours; IN2111 misses both; SE2101 is timetabled but has
  // no lecturer (its allocation was removed).
  const unscheduled: UnscheduledOffering[] = [
    {
      offeringId: 'off-in2101', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'Data Structures',
      batchId: 'batch-it', batchName: 'IT 2024 Batch', requiredHours: 4, plannedHours: 2,
      missingHours: 2, status: 'PARTLY_SCHEDULED',
    },
    {
      offeringId: 'off-in2111', semesterId: 'sem-1', subjectCode: 'IN2111', subjectName: 'Databases',
      batchId: 'batch-it', batchName: 'IT 2024 Batch', requiredHours: 4, plannedHours: 0,
      missingHours: 4, status: 'NOT_SCHEDULED',
    },
  ]
  const semesterAllocations: SemesterAllocation[] = [
    {
      id: 'alloc-1', offeringId: 'off-in2101', semesterId: 'sem-1', subjectCode: 'IN2101',
      subjectName: 'Data Structures', batchName: 'IT 2024 Batch', lecturerId: 'lec-perera',
      lecturerName: 'Dr. Nadeesha Perera', weeklyHours: 4, role: 'MAIN',
    },
  ]

  const row = (table: HTMLElement, code: string) =>
    within(table).getByText(new RegExp(`^${code} ·`)).closest('tr')!

  it('counts what is missing and links each subject to the right fix', async () => {
    setup({ unscheduled, semesterAllocations })
    renderApp('/coordinator/unscheduled')

    expect(await screen.findByRole('heading', { name: 'Unallocated Sessions' })).toBeInTheDocument()
    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Missing lecturers').previousSibling).toHaveTextContent('2')
    expect(within(summary).getByText('Missing timetable hours').previousSibling).toHaveTextContent('2')
    expect(within(summary).getByText('Missing both').previousSibling).toHaveTextContent('1')

    const table = screen.getByRole('table', { name: 'Sessions requiring allocation' })
    const partly = row(table, 'IN2101')
    expect(within(partly).getByText('2 of 4 hours planned')).toBeInTheDocument()
    expect(within(partly).getByText('Dr. Nadeesha Perera')).toBeInTheDocument()
    expect(within(partly).getByText('Partly scheduled')).toBeInTheDocument()
    expect(within(partly).getByRole('link', { name: 'Schedule: IN2101 IT 2024 Batch' })).toHaveAttribute(
      'href',
      '/coordinator/timetable?semesterId=sem-1&batchId=batch-it&offeringId=off-in2101',
    )

    const both = row(table, 'IN2111')
    expect(within(both).getByText('Unallocated')).toBeInTheDocument()
    expect(within(both).getByText('Not scheduled')).toBeInTheDocument()
    expect(within(both).getByRole('link', { name: 'Resolve allocation: IN2111 IT 2024 Batch' })).toHaveAttribute(
      'href',
      '/coordinator/allocations?semesterId=sem-1&offeringId=off-in2111',
    )

    const noLecturer = row(table, 'SE2101')
    expect(within(noLecturer).getByText('All hours planned')).toBeInTheDocument()
    expect(within(noLecturer).getByRole('link', { name: 'Allocate lecturer: SE2101 SE 2024 Batch' })).toBeInTheDocument()
  })

  it('filters by what is missing and by batch', async () => {
    setup({ unscheduled, semesterAllocations })
    const user = userEvent.setup()
    renderApp('/coordinator/unscheduled')

    const table = await screen.findByRole('table', { name: 'Sessions requiring allocation' })
    await user.selectOptions(screen.getByLabelText('Missing'), 'lecturer')
    expect(within(table).queryByText(/^IN2101 ·/)).not.toBeInTheDocument()
    expect(within(table).getByText(/^SE2101 ·/)).toBeInTheDocument()

    await user.selectOptions(screen.getByLabelText('Missing'), 'both')
    expect(within(table).getAllByRole('row')).toHaveLength(2)
    expect(within(table).getByText(/^IN2111 ·/)).toBeInTheDocument()

    await user.selectOptions(screen.getByLabelText('Missing'), '')
    await user.selectOptions(screen.getByLabelText('Batch'), 'batch-se')
    expect(within(table).getAllByRole('row')).toHaveLength(2)
    expect(within(table).getByText(/^SE2101 ·/)).toBeInTheDocument()
  })

  it('opens the builder form for the subject to schedule', async () => {
    setup({ unscheduled, semesterAllocations })
    const user = userEvent.setup()
    renderApp('/coordinator/unscheduled')

    await user.click(await screen.findByRole('link', { name: 'Schedule: IN2101 IT 2024 Batch' }))

    const dialog = await screen.findByRole('dialog', { name: 'Add Timetable Session' })
    expect(within(dialog).getByLabelText('Subject / Batch')).toHaveValue('off-in2101')
  })

  it('says when nothing is missing', async () => {
    setup({
      semesterAllocations: offerings.map((o, i) => ({
        ...semesterAllocations[0], id: `alloc-${i}`, offeringId: o.id, subjectCode: o.subjectCode,
      })),
    })
    renderApp('/coordinator/unscheduled')
    expect(
      await screen.findByText('Every subject in this semester has a lecturer and all its weekly hours in the timetable.'),
    ).toBeInTheDocument()
  })

  it('keeps students out of coordinator pages', async () => {
    setup({ user: { ...coordinator, roles: ['Student'] } })
    renderApp('/coordinator/unscheduled')

    await waitFor(() =>
      expect(screen.queryByRole('heading', { name: 'Unallocated Sessions' })).not.toBeInTheDocument(),
    )
  })
})
