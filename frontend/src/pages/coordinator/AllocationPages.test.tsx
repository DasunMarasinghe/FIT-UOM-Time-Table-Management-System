import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type {
  Allocation,
  LecturerWorkload,
  SessionChange,
} from '../../services/allocationService'

// Screens 04 (Lecturer Allocation), 38 (Workload Balance) and 09 (Session Changes).

const coordinator: User = {
  id: 'coord-1',
  email: 'coordinator@uom.example',
  fullName: 'Timetable Coordinator',
  roles: ['Coordinator'],
}

const lecturerUser: User = {
  id: 'lect-1',
  email: 'lecturer@uom.example',
  fullName: 'Kasun Wijesinghe',
  roles: ['Lecturer'],
}

const semester = {
  id: 'sem-1', academicYear: '2026/2027', number: 1, startDate: '2026-11-02', endDate: '2027-02-26',
  status: 'ACTIVE',
}

const offerings = [
  { id: 'off-in2101', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'OOP', batchId: 'b-24', batchName: 'IT 2024 Batch', expectedStudents: 110 },
  { id: 'off-in2104', semesterId: 'sem-1', subjectCode: 'IN2104', subjectName: 'OOAD', batchId: 'b-23', batchName: 'IT 2023 Batch', expectedStudents: 95 },
]

const allocation = (overrides: Partial<Allocation> = {}): Allocation => ({
  id: 'alloc-1', offeringId: 'off-in2101', semesterId: 'sem-1', subjectCode: 'IN2101', subjectName: 'OOP',
  batchName: 'IT 2024 Batch', lecturerId: 'lec-a', lecturerName: 'Dr. Asha Perera', weeklyHours: 6,
  role: 'MAIN', ...overrides,
})

const workload = (overrides: Partial<LecturerWorkload> = {}): LecturerWorkload => ({
  lecturerId: 'lec-a', lecturerName: 'Dr. Asha Perera', departmentCode: 'IT', maxWeeklyHours: 18,
  plannedWeeklyHours: 6, averageWeekHours: 6, busiestWeekHours: 6, busiestWeek: null, loadPercent: 33,
  status: 'OK', canTakeMore: true, ...overrides,
})

const change = (overrides: Partial<SessionChange> = {}): SessionChange => ({
  id: 'chg-1', occurrenceId: 'occ-1', type: 'CANCEL', subjectCode: 'IN2101', subjectName: 'OOP',
  batchId: 'b-24', batchName: 'IT 2024 Batch', lecturerName: 'Dr. Asha Perera', previousDate: '2026-10-26',
  previousStartTime: '08:15:00', previousEndTime: '10:15:00', previousHallName: 'Lecture Hall 01',
  newDate: null, newStartTime: null, newEndTime: null, newHallName: null, reason: 'Lecturer unavailable',
  changedBy: 'Timetable Coordinator', changedAt: '2026-10-20T04:00:00Z', ...overrides,
})

const paged = <T,>(items: T[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

interface Api {
  user?: User
  allocations?: Allocation[]
  workloads?: LecturerWorkload[]
  changes?: SessionChange[]
  createStatus?: 201 | 409
}

/** Signs in and answers the API from in-memory lists. */
function setup({
  user = coordinator,
  allocations = [allocation()],
  workloads = [workload()],
  changes = [],
  createStatus = 201,
}: Api = {}) {
  storeSession({ ...makeSession(), user })
  const store = { allocations: [...allocations], changes: [...changes] }

  const fetchMock = mockFetch(async (url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    const body = init?.body ? JSON.parse(String(init.body)) : null

    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/semesters') return paged([semester])
    if (pathname === '/api/v1/offerings') return paged(offerings)
    if (pathname === '/api/v1/departments') {
      return paged([
        { id: 'dep-it', code: 'IT', name: 'Information Technology' },
        { id: 'dep-cm', code: 'CM', name: 'Computational Mathematics' },
      ])
    }
    if (pathname === '/api/v1/allocations' && method === 'GET') return paged(store.allocations)
    if (pathname === '/api/v1/allocations' && method === 'POST') {
      if (createStatus === 409) {
        return jsonResponse({ status: 409, code: 'DUPLICATE', detail: 'A record with the same unique value already exists.' }, 409)
      }
      const offering = offerings.find((o) => o.id === body.offeringId)!
      const created = allocation({
        id: 'alloc-new', ...body, subjectCode: offering.subjectCode, batchName: offering.batchName,
        lecturerName: 'Dr. Bimal Silva',
      })
      store.allocations.push(created)
      return jsonResponse(created, 201)
    }
    if (pathname.startsWith('/api/v1/allocations/') && method === 'PUT') {
      const updated = allocation({ ...store.allocations[0], ...body })
      store.allocations[0] = updated
      return jsonResponse(updated)
    }
    if (pathname.startsWith('/api/v1/allocations/') && method === 'DELETE') {
      store.allocations = store.allocations.filter((a) => !pathname.endsWith(a.id))
      return new Response(null, { status: 204 })
    }
    if (pathname.endsWith('/lecturer-suggestions')) {
      return jsonResponse([
        {
          lecturerId: 'lec-b', lecturerName: 'Dr. Bimal Silva', departmentCode: 'IT', score: 85,
          currentWeeklyHours: 8, maxWeeklyHours: 18, freeWeeklyHours: 10, overLimit: false,
          reason: 'Same department and free on Mondays.', warning: null,
        },
        {
          lecturerId: 'lec-c', lecturerName: 'Ms. Chathu Fernando', departmentCode: 'CM', score: 40,
          currentWeeklyHours: 17, maxWeeklyHours: 18, freeWeeklyHours: 1, overLimit: true,
          reason: 'Other department.', warning: 'Taking this subject passes her weekly maximum.',
        },
      ])
    }
    if (pathname === '/api/v1/workload') {
      const department = searchParams.get('departmentId')
      return paged(department === 'dep-cm' ? workloads.filter((w) => w.departmentCode === 'CM') : workloads)
    }
    if (pathname.startsWith('/api/v1/lecturers/') && pathname.endsWith('/availability')) {
      return jsonResponse({
        lecturerId: 'lec-a', lecturerName: 'Dr. Asha Perera',
        windows: [
          { id: 'w1', dayOfWeek: 'TUESDAY', startTime: '13:15:00', endTime: '19:30:00', available: false, reason: 'Department meeting' },
        ],
      })
    }
    if (pathname === '/api/v1/session-changes') return paged(store.changes)
    if (pathname === '/api/v1/occurrences') {
      return jsonResponse([
        {
          id: 'occ-9', sessionId: 's-1', date: searchParams.get('from'), startTime: '08:15:00', endTime: '10:15:00',
          subjectCode: 'IN2101', sessionType: 'LECTURE', batchId: 'b-24', batchName: 'IT 2024 Batch',
          groupNumber: null, lecturerName: 'Dr. Asha Perera', hallName: 'Lecture Hall 01', isOnline: false,
          status: 'SCHEDULED',
        },
      ])
    }
    if (pathname === '/api/v1/occurrences/occ-9/cancel') {
      store.changes.unshift(change({ id: 'chg-new', occurrenceId: 'occ-9', previousDate: '2026-12-14', reason: body.reason }))
      return jsonResponse({ change: store.changes[0], warnings: [] })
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

describe('Lecturer Allocation (screen 04)', () => {
  it('lists allocations, unallocated subjects and the workload bars', async () => {
    setup()
    renderApp('/coordinator/allocations')

    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Total allocations').previousSibling).toHaveTextContent('1')
    expect(within(summary).getByText('Unallocated subjects').previousSibling).toHaveTextContent('1')

    const table = screen.getByRole('table', { name: 'Teaching allocations' })
    const assigned = within(table).getByRole('row', { name: /IN2101 — OOP/ })
    expect(within(assigned).getByText('Dr. Asha Perera')).toBeInTheDocument()
    expect(within(assigned).getByText('6 hrs')).toBeInTheDocument()
    expect(within(assigned).getByText('Assigned')).toBeInTheDocument()
    const open = within(table).getByRole('row', { name: /IN2104 — OOAD/ })
    expect(within(open).getByText('Unallocated')).toBeInTheDocument()

    const bars = screen.getByRole('list', { name: /Weekly hours/ })
    expect(within(bars).getByText('6/18 hours')).toBeInTheDocument()
  })

  it('filters by status', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/coordinator/allocations')

    await screen.findByRole('table', { name: 'Teaching allocations' })
    await user.selectOptions(screen.getByLabelText('Allocation status'), 'unallocated')
    const table = screen.getByRole('table', { name: 'Teaching allocations' })
    expect(within(table).queryByText(/IN2101/)).not.toBeInTheDocument()
    expect(within(table).getByText(/IN2104/)).toBeInTheDocument()
  })

  it('assigns the best suggested lecturer to an unallocated subject', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    renderApp('/coordinator/allocations')

    await user.click(await screen.findByRole('button', { name: 'Assign IN2104 IT 2023 Batch' }))
    const dialog = screen.getByRole('dialog', { name: 'Allocate Lecturer' })
    expect(within(dialog).getByLabelText('Subject')).toHaveValue('off-in2104')
    expect(within(dialog).getByLabelText('Batch')).toHaveValue('IT 2023 Batch · 95 students')
    await waitFor(() => expect(within(dialog).getByLabelText('Lecturer')).toHaveValue('lec-b'))
    expect(within(dialog).getByText(/Score 85\/100/)).toBeInTheDocument()

    await user.clear(within(dialog).getByLabelText('Weekly load (hours)'))
    await user.type(within(dialog).getByLabelText('Weekly load (hours)'), '8')
    await user.click(within(dialog).getByRole('button', { name: 'Save allocation' }))

    expect(await screen.findByText(/Allocated Dr. Bimal Silva to IN2104 \(IT 2023 Batch\), 8 hours a week/)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    const [, init] = calls(fetchMock, '/api/v1/allocations', 'POST')[0]
    expect(JSON.parse(String(init!.body))).toEqual({
      offeringId: 'off-in2104', lecturerId: 'lec-b', weeklyHours: 8, role: 'MAIN',
    })
  })

  it('opens the dialog for the subject named in the address (from Unallocated Sessions)', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/coordinator/allocations?semesterId=sem-1&offeringId=off-in2104')

    const dialog = await screen.findByRole('dialog', { name: 'Allocate Lecturer' })
    expect(within(dialog).getByLabelText('Subject')).toHaveValue('off-in2104')
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('warns about a lecturer over their limit and explains a duplicate', async () => {
    setup({ createStatus: 409 })
    const user = userEvent.setup()
    renderApp('/coordinator/allocations')

    await user.click(await screen.findByRole('button', { name: '+ Allocate Lecturer' }))
    const dialog = screen.getByRole('dialog', { name: 'Allocate Lecturer' })
    await user.selectOptions(within(dialog).getByLabelText('Subject'), 'off-in2101')
    await waitFor(() => expect(within(dialog).getByLabelText('Lecturer')).toHaveValue('lec-b'))
    await user.selectOptions(within(dialog).getByLabelText('Lecturer'), 'lec-c')
    expect(within(dialog).getByText(/passes her weekly maximum/)).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Save allocation' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      'This lecturer is already allocated to this subject.',
    )
  })

  it('checks the weekly load before saving', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    renderApp('/coordinator/allocations')

    await user.click(await screen.findByRole('button', { name: 'Assign IN2104 IT 2023 Batch' }))
    const dialog = screen.getByRole('dialog', { name: 'Allocate Lecturer' })
    await user.clear(within(dialog).getByLabelText('Weekly load (hours)'))
    await user.click(within(dialog).getByRole('button', { name: 'Save allocation' }))

    expect(within(dialog).getByLabelText('Weekly load (hours)')).toHaveAccessibleDescription(
      'Enter whole hours from 1 to 40.',
    )
    expect(calls(fetchMock, '/api/v1/allocations', 'POST')).toHaveLength(0)
  })

  it('edits and removes an allocation', async () => {
    const { fetchMock } = setup()
    const user = userEvent.setup()
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    renderApp('/coordinator/allocations')

    await user.click(await screen.findByRole('button', { name: 'Edit IN2101 Dr. Asha Perera' }))
    let dialog = screen.getByRole('dialog', { name: 'Edit allocation' })
    expect(within(dialog).getByLabelText('Subject')).toBeDisabled()
    expect(within(dialog).getByLabelText('Lecturer')).toHaveValue('lec-a')
    await user.selectOptions(within(dialog).getByLabelText('Role'), 'ASSISTANT')
    await user.click(within(dialog).getByRole('button', { name: 'Save allocation' }))

    expect(await screen.findByText(/Updated Dr. Asha Perera to IN2101/)).toBeInTheDocument()
    const [url, init] = calls(fetchMock, '/api/v1/allocations/alloc-1', 'PUT')[0]
    expect(String(url)).toContain('alloc-1')
    expect(JSON.parse(String(init!.body))).toMatchObject({ lecturerId: 'lec-a', weeklyHours: 6, role: 'ASSISTANT' })

    await user.click(await screen.findByRole('button', { name: 'Edit IN2101 Dr. Asha Perera' }))
    dialog = screen.getByRole('dialog', { name: 'Edit allocation' })
    await user.click(within(dialog).getByRole('button', { name: 'Remove allocation' }))

    expect(await screen.findByText('Removed Dr. Asha Perera from IN2101.')).toBeInTheDocument()
    expect(calls(fetchMock, '/api/v1/allocations/alloc-1', 'DELETE')).toHaveLength(1)
    const summary = screen.getByRole('region', { name: 'Summary' })
    await waitFor(() =>
      expect(within(summary).getByText('Unallocated subjects').previousSibling).toHaveTextContent('2'),
    )
  })
})

describe('Workload Balance (screen 38)', () => {
  const loads = [
    workload(),
    workload({
      lecturerId: 'lec-c', lecturerName: 'Ms. Chathu Fernando', departmentCode: 'CM',
      plannedWeeklyHours: 19, loadPercent: 106, status: 'OVER', canTakeMore: false,
    }),
    workload({ lecturerId: 'lec-z', lecturerName: 'Mr. Zero Hours', plannedWeeklyHours: 0, loadPercent: 0 }),
  ]

  it('sorts lecturers by weekly hours and flags the overloaded', async () => {
    setup({ workloads: loads })
    renderApp('/coordinator/workload')

    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('Active lecturers').previousSibling).toHaveTextContent('2')
    expect(within(summary).getByText('Average weekly load').previousSibling).toHaveTextContent('12.5 h')

    const rows = within(screen.getByRole('table', { name: 'Lecturer workload' })).getAllByRole('row')
    expect(rows[1]).toHaveTextContent('Ms. Chathu Fernando')
    expect(rows[1]).toHaveTextContent('Computational Mathematics')
    expect(within(rows[1]).getByText('Over limit')).toBeInTheDocument()
    expect(rows[2]).toHaveTextContent('Dr. Asha Perera')
    expect(rows[2]).toHaveTextContent('1') // one subject allocated
  })

  it('filters by department through the API', async () => {
    const { fetchMock } = setup({ workloads: loads })
    const user = userEvent.setup()
    renderApp('/coordinator/workload')

    await screen.findByRole('table', { name: 'Lecturer workload' })
    await user.selectOptions(screen.getByLabelText('Department'), 'dep-cm')

    await waitFor(() =>
      expect(within(screen.getByRole('table', { name: 'Lecturer workload' })).getAllByRole('row')).toHaveLength(2),
    )
    const last = calls(fetchMock, '/api/v1/workload', 'GET').at(-1)!
    expect(new URL(String(last[0]), 'http://localhost').searchParams.get('departmentId')).toBe('dep-cm')
  })

  it("shows a lecturer's availability read-only", async () => {
    setup({ workloads: loads })
    const user = userEvent.setup()
    renderApp('/coordinator/workload')

    await user.click(await screen.findByRole('button', { name: 'View availability of Dr. Asha Perera' }))
    const dialog = screen.getByRole('dialog', { name: 'Lecturer availability' })
    const table = await within(dialog).findByRole('table', { name: 'Availability of Dr. Asha Perera' })
    const tuesday = within(table).getByRole('row', { name: /Tuesday/ })
    expect(tuesday).toHaveTextContent('Unavailable')
    expect(tuesday).toHaveTextContent('Department meeting')
    expect(within(table).getByRole('row', { name: /Monday/ })).toHaveTextContent('Any time')

    await user.click(within(dialog).getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
})

describe('Session Changes (screen 09)', () => {
  const history = [
    change(),
    change({
      id: 'chg-2', type: 'RESCHEDULE', subjectCode: 'IN2102', previousDate: '2026-10-27', reason: 'Academic event',
      batchName: 'IT 2023 Batch', newDate: '2026-10-29', newStartTime: '13:15:00', newEndTime: '15:15:00',
    }),
    change({
      id: 'chg-3', type: 'RELOCATE', subjectCode: 'IN2103', previousDate: '2026-10-28', reason: 'Hall maintenance',
      newHallName: 'Lecture Hall 03',
    }),
  ]

  it('counts each kind of change and filters by type', async () => {
    setup({ changes: history })
    const user = userEvent.setup()
    renderApp('/coordinator/changes')

    const summary = await screen.findByRole('region', { name: 'Summary' })
    for (const label of ['Cancelled', 'Rescheduled', 'Relocated']) {
      expect(within(summary).getByText(label).previousSibling).toHaveTextContent('1')
    }
    const table = screen.getByRole('table', { name: 'Session changes' })
    expect(within(table).getByRole('row', { name: /IN2101 · 26 Oct/ })).toHaveTextContent('IT 2024 Batch + lecturer')

    await user.selectOptions(screen.getByLabelText('Change type'), 'RELOCATE')
    expect(within(table).getAllByRole('row')).toHaveLength(2)
    expect(within(table).getByText('Hall maintenance')).toBeInTheDocument()
  })

  it('shows what changed', async () => {
    setup({ changes: history })
    const user = userEvent.setup()
    renderApp('/coordinator/changes')

    await user.click(await screen.findByRole('button', { name: 'View details of IN2102 27 Oct' }))
    const dialog = screen.getByRole('dialog', { name: 'Details — IN2102 · 27 Oct' })
    expect(within(dialog).getByText('27 Oct 2026, 08:15–10:15, Lecture Hall 01')).toBeInTheDocument()
    expect(within(dialog).getByText('29 Oct 2026, 13:15–15:15, Lecture Hall 01')).toBeInTheDocument()
  })

  it('cancels a class with a reason and lists it', async () => {
    const { fetchMock } = setup({ changes: history })
    const user = userEvent.setup()
    renderApp('/coordinator/changes')

    await user.click(await screen.findByRole('button', { name: 'Cancel a class' }))
    const dialog = screen.getByRole('dialog', { name: 'Cancel session' })
    await user.clear(within(dialog).getByLabelText('Date'))
    await user.type(within(dialog).getByLabelText('Date'), '2026-12-14')
    await waitFor(() => expect(within(dialog).getByLabelText('Class')).toHaveValue('occ-9'))

    await user.click(within(dialog).getByRole('button', { name: 'Confirm cancellation' }))
    expect(within(dialog).getByLabelText('Reason')).toHaveAccessibleDescription(
      'Give a reason; students will see it.',
    )

    await user.type(within(dialog).getByLabelText('Reason'), 'Lecturer at a conference')
    await user.click(within(dialog).getByRole('button', { name: 'Confirm cancellation' }))

    expect(await screen.findByText(/Cancelled IN2101 on 14 Dec 2026 at 08:15/)).toBeInTheDocument()
    const [, init] = calls(fetchMock, '/api/v1/occurrences/occ-9/cancel', 'POST')[0]
    expect(JSON.parse(String(init!.body))).toEqual({ reason: 'Lecturer at a conference' })
    const summary = screen.getByRole('region', { name: 'Summary' })
    await waitFor(() =>
      expect(within(summary).getByText('Cancelled').previousSibling).toHaveTextContent('2'),
    )
  })
})

describe('Who can open these screens', () => {
  it.each(['/coordinator/allocations', '/coordinator/workload', '/coordinator/changes'])(
    'keeps a lecturer out of %s',
    async (path) => {
      setup({ user: lecturerUser })
      renderApp(path)
      expect(await screen.findByRole('heading', { name: 'Lecturer Dashboard' })).toBeInTheDocument()
    },
  )

  it('shows the new pages in the coordinator menu', async () => {
    setup()
    renderApp('/coordinator/allocations')
    const nav = await screen.findByRole('navigation')
    for (const name of ['Lecturer Allocation', 'Workload Balance', 'Session Changes']) {
      expect(within(nav).getByRole('link', { name: new RegExp(name) })).toBeInTheDocument()
    }
  })
})
