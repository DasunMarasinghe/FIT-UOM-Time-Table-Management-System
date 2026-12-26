import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import {
  jsonResponse,
  makeSession,
  mockFetch,
  renderApp,
  storeSession,
  testUser,
} from '../../test/helpers'
import type { User } from '../../services/authService'
import type { MyClass } from '../../services/meService'
import type {
  Notice,
  StudentClass,
  StudentProfile,
} from '../../services/studentService'
import {
  adminNavItems,
  studentNavItems,
} from '../../components/layout/navigation'
import { addDays, mondayOf, sriLankaToday } from './studentDates'

const student: User = {
  id: 'student-1',
  email: 'student@uom.example',
  fullName: 'Sample Student',
  roles: ['Student'],
}

const profile: StudentProfile = {
  fullName: 'Sample Student',
  email: 'student@uom.example',
  batchId: 'batch-it-2024',
  batchName: 'IT 2024 Batch',
  programmeName: 'BSc (Hons) in Information Technology',
  intakeYear: 2024,
}

const today = sriLankaToday()

function makeClass(overrides: Partial<StudentClass>): StudentClass {
  return {
    id: crypto.randomUUID(),
    date: today,
    startTime: '23:58:00',
    endTime: '23:59:00',
    subjectCode: 'IN2101',
    sessionType: 'LECTURE',
    batchName: 'IT 2024 Batch',
    groupNumber: null,
    lecturerName: 'Dr. Nadeesha Perera',
    isOnline: false,
    status: 'SCHEDULED',
    ...overrides,
  }
}

function asMyClass(c: StudentClass): MyClass {
  return {
    occurrenceId: c.id, date: c.date, startTime: c.startTime, endTime: c.endTime,
    subjectCode: c.subjectCode, subjectName: 'Data Structures', sessionType: c.sessionType,
    source: 'TIMETABLE', batchId: 'batch-it-2024', batchName: c.batchName, groupNumber: c.groupNumber,
    lecturerName: c.lecturerName, hallName: 'Lecture Hall 01', isOnline: c.isOnline, status: c.status,
    changedRecently: false, change: null,
  }
}

interface Api {
  user?: User
  profile?: StudentProfile
  classes?: StudentClass[]
  unread?: number
  notices?: Notice[]
  failClasses?: boolean
}

/** Signs in as the user and answers the API calls the student pages make. */
function setup({
  user = student,
  profile: p = profile,
  classes = [],
  unread = 0,
  notices = [],
  failClasses = false,
}: Api = {}) {
  storeSession({ ...makeSession(), user })

  return mockFetch((url) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')

    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/student/profile') return jsonResponse(p)
    if (pathname === '/api/v1/student/occurrences') {
      if (failClasses) return jsonResponse({}, 500)
      const from = searchParams.get('from')!
      const to = searchParams.get('to')!
      return jsonResponse(classes.filter((c) => c.date >= from && c.date <= to))
    }
    if (pathname === '/api/v1/me/timetable') {
      // The timetable page reads the same classes through /me/timetable.
      const monday = mondayOf(searchParams.get('week') ?? today)
      const days = [0, 1, 2, 3, 4, 5, 6].map((i) => {
        const date = addDays(monday, i)
        return { date, classes: classes.filter((c) => c.date === date).map(asMyClass) }
      })
      return jsonResponse({ view: p.batchId ? 'BATCH' : 'NONE', weekStart: monday, days, movedAway: [] })
    }
    if (pathname === '/api/v1/semesters') return jsonResponse({ items: [], page: 1, pageSize: 100, total: 0 })
    if (pathname === '/api/v1/notifications/unread-count') return jsonResponse({ unread })
    if (pathname === '/api/v1/notifications') {
      return jsonResponse({ items: notices, page: 1, pageSize: 50, total: notices.length })
    }
    return jsonResponse({}, 404)
  })
}

describe('Student representatives', () => {
  const rep: User = { ...student, roles: ['StudentRep'] }

  it('see the student dashboard', async () => {
    setup({ user: rep })
    renderApp('/dashboard')

    expect(await screen.findByRole('heading', { name: 'Student Dashboard' })).toBeInTheDocument()
  })

  it('open their batch timetable from a notice', async () => {
    const fetchMock = setup({ user: rep })
    renderApp('/timetable')

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([u]) => String(u).startsWith('/api/v1/me/timetable'))).toBe(true),
    )
  })
})

describe('Student dashboard', () => {
  it('shows the student dashboard with the batch and summary', async () => {
    setup({
      classes: [
        makeClass({ subjectCode: 'IN2101' }),
        makeClass({ subjectCode: 'IN2111', status: 'CANCELLED' }),
      ],
      unread: 3,
    })
    renderApp('/dashboard')

    expect(
      await screen.findByText('IT 2024 Batch · BSc (Hons) in Information Technology'),
    ).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Student Dashboard' })).toBeInTheDocument()

    const summary = screen.getByRole('region', { name: 'Summary' })
    // The cancelled class does not count.
    expect(within(summary).getByText('Classes today').previousSibling).toHaveTextContent('1')
    expect(within(summary).getByText('Unread notices').previousSibling).toHaveTextContent('3')
    expect(within(summary).getByText(/^Next class · Today, 23:58/)).toBeInTheDocument()

    const table = screen.getByRole('table', { name: "Today's classes" })
    expect(within(table).getByText('IN2101')).toBeInTheDocument()
    expect(within(table).getByText('Cancelled')).toBeInTheDocument()
  })

  it('says when there are no classes today', async () => {
    setup({ classes: [] })
    renderApp('/dashboard')

    expect(await screen.findByText('No classes today.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('asks a student without a batch to contact the administrator', async () => {
    setup({
      profile: { ...profile, batchId: null, batchName: null, programmeName: null, intakeYear: null },
    })
    renderApp('/dashboard')

    expect(
      await screen.findByRole('heading', { name: 'Your account is not linked to a batch yet' }),
    ).toBeInTheDocument()
  })

  it('shows an error if the classes cannot be loaded', async () => {
    setup({ failClasses: true })
    renderApp('/dashboard')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load your information')
  })

  it('only asks the API for the student’s own data', async () => {
    const fetchMock = setup()
    renderApp('/dashboard')
    await screen.findByText('No classes today.')

    const urls = fetchMock.mock.calls.map(([input]) => String(input))
    expect(urls.some((u) => u.startsWith('/api/v1/student/occurrences?'))).toBe(true)
    // No batch id is sent: the server takes it from the student's account.
    expect(urls.some((u) => u.includes('batchId'))).toBe(false)
  })
})

describe('What a student may open', () => {
  it('shows only the student navigation', async () => {
    setup()
    renderApp('/dashboard')
    await screen.findByText('No classes today.')

    const nav = screen.getByRole('navigation', { name: 'Main navigation' })
    for (const item of studentNavItems) {
      expect(within(nav).getByRole('link', { name: item.label })).toHaveAttribute('href', item.to)
    }
    for (const item of adminNavItems.filter((i) => i.to.startsWith('/admin'))) {
      expect(within(nav).queryByRole('link', { name: item.label })).not.toBeInTheDocument()
    }
  })

  it.each(['/admin/users', '/admin/reports', '/admin/audit-log'])(
    'is sent back to the student dashboard from %s',
    async (path) => {
      setup()
      renderApp(path)

      expect(await screen.findByRole('heading', { name: 'Student Dashboard' })).toBeInTheDocument()
    },
  )

  it('is taken to their own timetable from /timetable', async () => {
    setup()
    renderApp('/timetable')

    expect(await screen.findByRole('heading', { name: 'Student Timetable' })).toBeInTheDocument()
  })
})

describe('Student pages are for students only', () => {
  it.each(['/student/timetable', '/student/notifications'])(
    'an admin is sent to the admin dashboard from %s',
    (path) => {
      setup({ user: testUser })
      renderApp(path)

      expect(screen.getByRole('heading', { name: 'Administrator Dashboard' })).toBeInTheDocument()
    },
  )

  it('a lecturer is sent to their own dashboard', () => {
    setup({ user: { ...testUser, roles: ['Lecturer'] } })
    renderApp('/student/timetable')

    expect(screen.getByRole('heading', { name: 'Lecturer Dashboard' })).toBeInTheDocument()
  })

  it('a signed-out visitor is sent to the login page', () => {
    renderApp('/student/timetable')

    expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
  })
})

describe('My Timetable', () => {
  const monday = mondayOf(today)

  it('lists this week’s classes by day and moves between weeks', async () => {
    setup({
      classes: [
        makeClass({ date: monday, subjectCode: 'IN2101' }),
        makeClass({ date: addDays(monday, 3), subjectCode: 'CM2111', sessionType: 'LAB', groupNumber: 1 }),
        makeClass({ date: addDays(monday, 7), subjectCode: 'IS2101' }),
      ],
    })
    const user = userEvent.setup()
    renderApp('/student/timetable')

    const mondayColumn = await screen.findByRole('region', { name: /^Monday/ })
    expect(await within(mondayColumn).findByText('IN2101 · Data Structures')).toBeInTheDocument()
    expect(within(mondayColumn).getByText('Lecture · Dr. Nadeesha Perera · Lecture Hall 01')).toBeInTheDocument()
    const thursday = screen.getByRole('region', { name: /^Thursday/ })
    expect(within(thursday).getByText('Lab · G1 · Dr. Nadeesha Perera · Lecture Hall 01')).toBeInTheDocument()
    expect(screen.queryByText(/^IS2101/)).not.toBeInTheDocument()

    // The filter row names the batch; the grid links to calendar export.
    const filters = screen.getByRole('region', { name: 'Timetable filters' })
    expect(
      await within(filters).findByText('IT 2024 Batch · BSc (Hons) in Information Technology'),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Export to calendar' })).toHaveAttribute('href', '/account/calendar')

    await user.click(screen.getByRole('button', { name: 'Next week' }))

    expect(await screen.findByText('IS2101 · Data Structures')).toBeInTheDocument()
    expect(screen.queryByText(/^IN2101/)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'This week' }))
    expect(await screen.findByText('IN2101 · Data Structures')).toBeInTheDocument()
  })

  it('says when a week has no classes', async () => {
    setup({ classes: [] })
    renderApp('/student/timetable')

    expect(await screen.findByText('No classes this week.')).toBeInTheDocument()
  })

  it('asks a student without a batch to contact the administrator', async () => {
    setup({
      profile: { ...profile, batchId: null, batchName: null, programmeName: null, intakeYear: null },
    })
    renderApp('/student/timetable')

    expect(
      await screen.findByRole('heading', { name: 'Your account is not linked to a batch yet' }),
    ).toBeInTheDocument()
  })
})

describe('Notifications', () => {
  it('lists the student’s notices and marks unread ones', async () => {
    setup({
      notices: [
        {
          id: 'n1', type: 'TIMETABLE_CHANGE', title: 'IN2101 moved', body: 'Moved to Hall 2.',
          link: null, createdAt: '2026-12-01T04:00:00Z', readAt: null,
        },
        {
          id: 'n2', type: 'GENERAL', title: 'Welcome', body: 'Semester starts.',
          link: null, createdAt: '2026-11-01T04:00:00Z', readAt: '2026-11-02T04:00:00Z',
        },
      ],
    })
    renderApp('/student/notifications')

    expect(await screen.findByText('IN2101 moved')).toBeInTheDocument()
    expect(screen.getByText('Welcome')).toBeInTheDocument()
    await waitFor(() => expect(screen.getAllByText('New')).toHaveLength(1))
  })

  it('marks a notice as read', async () => {
    setup({
      notices: [
        {
          id: 'n1', type: 'TIMETABLE_CHANGE', title: 'IN2101 moved', body: 'Moved to Hall 2.',
          link: null, createdAt: '2026-12-01T04:00:00Z', readAt: null,
        },
      ],
    })
    // The server answers the "read" call with no content.
    const answer = globalThis.fetch
    vi.stubGlobal('fetch', (input: RequestInfo | URL, init?: RequestInit) =>
      init?.method === 'POST' ? Promise.resolve(new Response(null, { status: 204 })) : answer(input, init),
    )
    renderApp('/student/notifications')

    await userEvent.click(await screen.findByRole('button', { name: 'Mark IN2101 moved as read' }))
    await waitFor(() => expect(screen.queryByText('New')).not.toBeInTheDocument())
  })
})
