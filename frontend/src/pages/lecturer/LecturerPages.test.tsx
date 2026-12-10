import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { MyClass, MyTimetable, PersonalDashboard } from '../../services/meService'
import { lecturerNavItems } from '../../components/layout/navigation'
import { addDays, mondayOf, sriLankaToday } from '../student/studentDates'

const lecturer: User = {
  id: 'lecturer-1',
  email: 'lecturer@uom.example',
  fullName: 'Kasun Wijesinghe',
  roles: ['Lecturer'],
}

const today = sriLankaToday()
const monday = mondayOf(today)

function makeClass(overrides: Partial<MyClass> = {}): MyClass {
  return {
    occurrenceId: crypto.randomUUID(),
    date: today,
    startTime: '23:00:00',
    endTime: '23:59:00',
    subjectCode: 'IN2111',
    subjectName: 'Data Structures',
    sessionType: 'LECTURE',
    source: 'TIMETABLE',
    batchId: 'batch-1',
    batchName: 'IT 2024 Batch',
    groupNumber: null,
    lecturerName: 'Dr. Kasun Wijesinghe',
    hallName: 'Lecture Hall 02',
    isOnline: false,
    status: 'SCHEDULED',
    changedRecently: false,
    change: null,
    ...overrides,
  }
}

function week(start: string, classes: MyClass[], view: MyTimetable['view'] = 'LECTURER'): MyTimetable {
  return {
    view,
    weekStart: start,
    days: [0, 1, 2, 3, 4].map((i) => {
      const date = addDays(start, i)
      return { date, classes: classes.filter((c) => c.date === date) }
    }),
    movedAway: [],
  }
}

function dashboard(overrides: Partial<PersonalDashboard> = {}): PersonalDashboard {
  return {
    today,
    todayClasses: [],
    nextClass: null,
    classesThisWeek: 0,
    hoursThisWeek: 0,
    changesThisWeek: [],
    pendingRequests: 0,
    requestsNeedingNewTime: 0,
    unreadNotifications: 0,
    ...overrides,
  }
}

function setup(api: {
  dashboard?: PersonalDashboard | 'not-linked'
  classes?: MyClass[]
  view?: MyTimetable['view']
}) {
  storeSession({ ...makeSession(), user: lecturer })

  return mockFetch((url) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')

    if (pathname === '/api/v1/dashboard/lecturer') {
      return api.dashboard === 'not-linked'
        ? jsonResponse({ status: 403, code: 'NOT_A_LECTURER', detail: 'Your account is not linked.' }, 403)
        : jsonResponse(api.dashboard ?? dashboard())
    }

    if (pathname === '/api/v1/me/timetable') {
      const start = mondayOf(searchParams.get('week') ?? today)
      return jsonResponse(week(start, api.classes ?? [], api.view))
    }

    return jsonResponse({ message: `Unexpected ${url}` }, 404)
  })
}

describe('Lecturer Dashboard (screen 18)', () => {
  it('shows the summary, upcoming classes and this week\'s changes', async () => {
    const later = makeClass({ subjectCode: 'IN2101', date: addDays(today, 1) })
    const moved = makeClass({
      subjectCode: 'CM2111',
      status: 'MOVED',
      change: {
        type: 'RESCHEDULE',
        reason: 'Lecturer at a conference',
        previousDate: today,
        previousStartTime: '08:15:00',
        previousEndTime: '10:15:00',
        previousHallName: 'Lecture Hall 01',
        changedAt: new Date().toISOString(),
      },
    })
    setup({
      dashboard: dashboard({
        todayClasses: [makeClass()],
        hoursThisWeek: 6,
        pendingRequests: 2,
        unreadNotifications: 3,
        changesThisWeek: [moved],
      }),
      classes: [makeClass(), later],
    })

    renderApp('/dashboard')

    expect(await screen.findByRole('heading', { name: 'Lecturer Dashboard' })).toBeInTheDocument()
    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('6 h')).toBeInTheDocument()
    expect(within(summary).getByText('2')).toBeInTheDocument()
    expect(within(summary).getByText('3')).toBeInTheDocument()

    const upcoming = screen.getByRole('table', { name: 'Upcoming teaching sessions' })
    expect(within(upcoming).getByText('IN2111')).toBeInTheDocument()
    expect(within(upcoming).getByText('IN2101')).toBeInTheDocument()
    expect(within(upcoming).getByText('Today')).toBeInTheDocument()

    expect(screen.getByText(/Moved from .*: Lecturer at a conference/)).toBeInTheDocument()
  })

  it('explains when the account is not linked to a lecturer record', async () => {
    setup({ dashboard: 'not-linked' })

    renderApp('/dashboard')

    expect(
      await screen.findByRole('heading', { name: /not linked to a lecturer record/ }),
    ).toBeInTheDocument()
  })

  it('shows the lecturer menu', async () => {
    setup({})
    renderApp('/dashboard')

    const nav = await screen.findByRole('navigation', { name: 'Main navigation' })
    for (const item of lecturerNavItems) {
      expect(within(nav).getByRole('link', { name: item.label })).toBeInTheDocument()
    }
  })
})

describe('Lecturer Timetable (screen 19)', () => {
  it('shows the week by day, with cancelled classes marked', async () => {
    setup({
      classes: [
        makeClass({ date: monday, startTime: '08:15:00', endTime: '10:15:00' }),
        makeClass({ date: addDays(monday, 2), subjectCode: 'IN2121', status: 'CANCELLED' }),
      ],
    })

    renderApp('/lecturer/timetable')

    const mondayColumn = await screen.findByRole('region', { name: /^Monday/ })
    // The heading names the day once and the date once ("Monday" then "7 Dec 2026").
    const dayTitle = within(mondayColumn).getByRole('heading', { level: 3 })
    expect(dayTitle.firstChild?.textContent).toBe('Monday')
    expect(within(mondayColumn).getByText('IN2111 · Data Structures')).toBeInTheDocument()
    expect(within(mondayColumn).getByText('08:15–10:15')).toBeInTheDocument()

    const wednesday = screen.getByRole('region', { name: /^Wednesday/ })
    expect(within(wednesday).getByText('Cancelled')).toBeInTheDocument()

    expect(screen.getByRole('link', { name: 'Export to calendar' })).toHaveAttribute('href', '/account/calendar')
  })

  it('moves between weeks', async () => {
    const fetchMock = setup({})
    renderApp('/lecturer/timetable')
    await screen.findByText('No classes this week.')

    await userEvent.click(screen.getByRole('button', { name: 'Next week' }))

    await screen.findByText('No classes this week.')
    const weeks = fetchMock.mock.calls
      .map(([input]) => new URL(String(input), 'http://localhost'))
      .filter((u) => u.pathname === '/api/v1/me/timetable')
      .map((u) => u.searchParams.get('week'))
    expect(weeks).toContain(addDays(monday, 7))
  })

  it('explains when the account is not linked', async () => {
    setup({ view: 'NONE' })
    renderApp('/lecturer/timetable')

    expect(
      await screen.findByRole('heading', { name: /not linked to a lecturer record/ }),
    ).toBeInTheDocument()
  })

  it('a student cannot open it', async () => {
    storeSession({
      ...makeSession(),
      user: { ...lecturer, roles: ['Student'] },
    })
    mockFetch(() => jsonResponse({}, 404))

    renderApp('/lecturer/timetable')

    expect(await screen.findByRole('heading', { name: 'Student Dashboard' })).toBeInTheDocument()
  })
})
