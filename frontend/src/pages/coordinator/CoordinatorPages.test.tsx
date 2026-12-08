import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import {
  jsonResponse,
  makeSession,
  mockFetch,
  renderApp,
  storeSession,
  testUser,
} from '../../test/helpers'
import type { User } from '../../services/authService'
import type {
  ClashFixes,
  CoordinatorDashboard,
  Offering,
  Semester,
  Session,
  TimetableProblem,
  UnscheduledOffering,
} from '../../services/timetableService'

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
    groupNumber: null, classCount: 14, ...overrides,
  }
}

const paged = <T,>(items: T[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

interface Api {
  user?: User
  sessions?: Session[]
  createStatus?: 201 | 400 | 409
  problems?: TimetableProblem[]
  fixes?: ClashFixes
  unscheduled?: UnscheduledOffering[]
  dashboard?: CoordinatorDashboard
}

/** Signs in and answers the timetable API calls from an in-memory store. */
function setup({
  user = coordinator,
  sessions = [],
  createStatus = 201,
  problems = [],
  fixes,
  unscheduled = [],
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
      return jsonResponse({
        hasHardClashes: false, classCount: 14, hardClashes: [],
        warnings: [{ code: 'HALL_CLOSED', message: 'Lecture Hall 01 is closed then.', date: '2026-12-14' }],
      })
    }
    if (pathname === '/api/v1/sessions' && method === 'POST') {
      if (createStatus === 409) {
        return jsonResponse({
          status: 409, title: 'Timetable clash', code: 'HALL_CLASH',
          detail: 'Lecture Hall 01 is booked for IN2111.',
          clashes: [
            { code: 'HALL_CLASH', message: 'Lecture Hall 01 is booked for IN2111, Mon 14 Dec.', date: '2026-12-14' },
            { code: 'HALL_CLASH', message: 'Lecture Hall 01 is booked for IN2111, Mon 21 Dec.', date: '2026-12-21' },
          ],
          warnings: [],
        }, 409)
      }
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
      return jsonResponse({ session: makeSessionRow(body), warnings: [] })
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
    if (pathname === '/api/v1/clashes') return jsonResponse(problems)
    if (pathname.startsWith('/api/v1/clashes/') && fixes) return jsonResponse(fixes)
    if (pathname.startsWith('/api/v1/occurrences/') && pathname.endsWith('/reschedule')) {
      return jsonResponse({ change: {}, warnings: [] })
    }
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

    const nav = screen.getByRole('navigation')
    expect(within(nav).getByRole('link', { name: /Timetable Planner/ })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: /Problems & Fixes/ })).toBeInTheDocument()
  })

  it('explains when no semester is active', async () => {
    setup()
    renderApp('/dashboard')

    expect(await screen.findByRole('alert')).toHaveTextContent('No semester is active yet')
  })
})

describe('Timetable planner', () => {
  it('shows each session under its day', async () => {
    setup({
      sessions: [
        makeSessionRow(),
        makeSessionRow({ id: 's2', subjectCode: 'IN2111', dayOfWeek: 'WEDNESDAY', sessionType: 'LAB', groupNumber: 2, recurrence: 'ODD_WEEKS' }),
      ],
    })
    renderApp('/coordinator/timetable')

    const monday = await screen.findByRole('region', { name: 'Monday' })
    expect(within(monday).getByText('08:15–10:15 · IN2101')).toBeInTheDocument()
    expect(within(monday).getByText('Dr. Nadeesha Perera')).toBeInTheDocument()

    const wednesday = screen.getByRole('region', { name: 'Wednesday' })
    expect(within(wednesday).getByText(/Lab · G2/)).toBeInTheDocument()
    expect(within(wednesday).getByText('Odd weeks')).toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Tuesday' })).getByText('No sessions')).toBeInTheDocument()
  })

  it('adds a session with the chosen values', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add session' }))
    const form = screen.getByRole('form', { name: 'Add session' })
    await user.selectOptions(within(form).getByLabelText('Subject'), 'off-in2111')
    await waitFor(() =>
      expect(within(form).getByLabelText('Lecturer')).toHaveValue('lec-perera'),
    )
    await user.selectOptions(within(form).getByLabelText('Hall'), 'hall-l2')
    await user.selectOptions(within(form).getByLabelText('Day'), 'TUESDAY')
    await user.click(within(form).getByRole('button', { name: 'Save session' }))

    expect(await screen.findByText(/Saved IN2111 on Tuesdays: 14 classes/)).toBeInTheDocument()
    const [, init] = calls(fetchMock, '/api/v1/sessions', 'POST')[0]
    expect(JSON.parse(String(init!.body))).toMatchObject({
      offeringId: 'off-in2111', lecturerId: 'lec-perera', hallId: 'hall-l2', dayOfWeek: 'TUESDAY',
      startTime: '08:15:00', endTime: '10:15:00', sessionType: 'LECTURE', recurrence: 'WEEKLY',
      onceDate: null, groupNumber: null,
    })
    expect(await within(await screen.findByRole('region', { name: 'Tuesday' })).findByText(/IN2111/)).toBeInTheDocument()
  })

  it('lists every clash when the save is refused', async () => {
    setup({ createStatus: 409 })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add session' }))
    await user.selectOptions(screen.getByLabelText('Hall'), 'hall-l1')
    await user.click(screen.getByRole('button', { name: 'Save session' }))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Lecture Hall 01 is booked for IN2111.')
    expect(within(alert).getAllByRole('listitem')).toHaveLength(2)
  })

  it('shows a field error next to the field', async () => {
    setup({ createStatus: 400 })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add session' }))
    await user.click(screen.getByRole('button', { name: 'Save session' }))

    expect(await screen.findByText('A session cannot start before 08:15.')).toBeInTheDocument()
  })

  it('checks for clashes and shows warnings without saving', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add session' }))
    await user.click(screen.getByRole('button', { name: 'Check for clashes' }))

    expect(await screen.findByText('No clashes. Saving would create 14 classes.')).toBeInTheDocument()
    expect(screen.getByText(/Lecture Hall 01 is closed then/)).toBeInTheDocument()
    expect(calls(fetchMock, '/api/v1/sessions', 'POST')).toHaveLength(0)
  })

  it('fills in day, time and hall from a free time', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/coordinator/timetable')

    await user.click(await screen.findByRole('button', { name: 'Add session' }))
    await user.click(screen.getByRole('button', { name: 'Find a free time' }))
    await user.click(await screen.findByRole('button', { name: 'Use this time' }))

    expect(screen.getByLabelText('Day')).toHaveValue('WEDNESDAY')
    expect(screen.getByLabelText('Starts')).toHaveValue('13:15')
    expect(screen.getByLabelText('Ends')).toHaveValue('15:15')
    expect(screen.getByLabelText('Hall')).toHaveValue('hall-l2')
  })

  it('lets an admin in', async () => {
    setup({ user: testUser })
    renderApp('/coordinator/timetable')
    expect(await screen.findByRole('heading', { name: 'Timetable Planner' })).toBeInTheDocument()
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

    await screen.findByRole('region', { name: 'Monday' })
    await user.selectOptions(screen.getByLabelText('View by'), 'lecturer')
    expect(screen.getByLabelText('Lecturer')).toHaveValue('lec-fernando')
    await user.selectOptions(screen.getByLabelText('Lecturer'), 'lec-perera')

    const thursday = await screen.findByRole('region', { name: 'Thursday' })
    expect(within(thursday).getByText('13:15–14:15 · SE2101')).toBeInTheDocument()
    expect(within(thursday).getByText('SE 2024 Batch')).toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Monday' })).getByText('IT 2024 Batch')).toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Friday' })).getByText('No sessions')).toBeInTheDocument()
    // 2 hours every week, plus 1 hour in odd weeks only.
    expect(screen.getByText('2 sessions · 2.5 hours in a normal week')).toBeInTheDocument()

    // New sessions are added from a batch's week, where its subjects are known.
    expect(screen.queryByRole('button', { name: 'Add session' })).not.toBeInTheDocument()
    const lastGet = calls(fetchMock, '/api/v1/sessions', 'GET').at(-1)!
    const query = new URL(String(lastGet[0]), 'http://localhost').searchParams
    expect(query.get('lecturerId')).toBe('lec-perera')
    expect(query.has('batchId')).toBe(false)
  })

  it("shows one hall's week and edits a session from it", async () => {
    const { fetchMock } = setup({ sessions: mixedWeek() })
    const user = userEvent.setup()
    renderApp('/coordinator/timetable?view=hall&hallId=hall-l2')

    const friday = await screen.findByRole('region', { name: 'Friday' })
    expect(within(friday).getByText('Ms. Ishara Fernando')).toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Monday' })).getByText('No sessions')).toBeInTheDocument()

    const card = within(friday).getByRole('article', { name: 'IN2111 Lecture' })
    await user.click(within(card).getByRole('button', { name: 'Edit' }))
    const form = screen.getByRole('form', { name: 'Edit session' })
    await user.selectOptions(within(form).getByLabelText('Hall'), 'hall-l1')
    await user.click(within(form).getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText(/Saved IN2101 on Fridays/)).toBeInTheDocument()
    const [url, init] = calls(fetchMock, '/api/v1/sessions/s-fernando', 'PUT')[0]
    expect(String(url)).toContain('s-fernando')
    expect(JSON.parse(String(init!.body))).toMatchObject({ hallId: 'hall-l1', lecturerId: 'lec-fernando' })
  })
})

describe('Problems and fixes', () => {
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
    expect(within(table).getByText('Every class (2)')).toBeInTheDocument()

    await user.click(within(table).getByRole('button', { name: 'Show fixes' }))
    await user.click(await screen.findByRole('button', { name: 'Apply to the session' }))

    expect(await screen.findByText(/Applied: Move to Lecture Hall 02/)).toBeInTheDocument()
    const [, init] = calls(fetchMock, '/api/v1/sessions/session-1', 'PUT')[0]
    expect(JSON.parse(String(init!.body))).toEqual(update)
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

    await user.click(await screen.findByRole('button', { name: 'Show fixes' }))
    const reason = await screen.findByLabelText('Reason (students will see it)')
    await user.clear(reason)
    await user.type(reason, 'Projector repair in Hall 01')
    await user.click(screen.getByRole('button', { name: 'Move this class' }))

    await screen.findByText(/Applied: Move the Mon 14 Dec class/)
    const [, init] = calls(fetchMock, '/api/v1/occurrences/occ-9/reschedule', 'POST')[0]
    expect(JSON.parse(String(init!.body))).toEqual({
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

describe('Unscheduled subjects', () => {
  it('opens the planner form for the subject to schedule', async () => {
    setup({
      unscheduled: [{
        offeringId: 'off-in2111', semesterId: 'sem-1', subjectCode: 'IN2111', subjectName: 'Databases',
        batchId: 'batch-it', batchName: 'IT 2024 Batch', requiredHours: 4, plannedHours: 0,
        missingHours: 4, status: 'NOT_SCHEDULED',
      }],
    })
    const user = userEvent.setup()
    renderApp('/coordinator/unscheduled')

    const row = (await screen.findByRole('cell', { name: 'IN2111 · Databases' })).closest('tr')!
    expect(within(row).getByText('Not scheduled')).toBeInTheDocument()
    await user.click(within(row).getByRole('button', { name: 'Schedule' }))

    const form = await screen.findByRole('form', { name: 'Add session' })
    expect(within(form).getByLabelText('Subject')).toHaveValue('off-in2111')
  })

  it('keeps students out of coordinator pages', async () => {
    setup({ user: { ...coordinator, roles: ['Student'] } })
    renderApp('/coordinator/unscheduled')

    await waitFor(() =>
      expect(screen.queryByRole('heading', { name: 'Unscheduled Subjects' })).not.toBeInTheDocument(),
    )
  })
})
