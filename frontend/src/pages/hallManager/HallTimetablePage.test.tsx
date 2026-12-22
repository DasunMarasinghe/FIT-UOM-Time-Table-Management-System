import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { MyClass, MyTimetable } from '../../services/meService'
import { addDays, mondayOf, sriLankaToday } from '../student/studentDates'

// Screen 23: the hall manager's weekly timetable.

const manager: User = { id: 'hm-1', email: 'halls@uom.example', fullName: 'Hall Manager', roles: ['HallManager'] }

const monday = mondayOf(sriLankaToday())

function makeClass(overrides: Partial<MyClass>): MyClass {
  return {
    occurrenceId: crypto.randomUUID(),
    date: monday,
    startTime: '08:15:00',
    endTime: '10:15:00',
    subjectCode: 'IN2101',
    subjectName: 'Data Structures',
    sessionType: 'LECTURE',
    source: 'TIMETABLE',
    batchId: 'batch-1',
    batchName: 'IT 2024 Batch',
    groupNumber: null,
    lecturerName: 'Dr. Kasun Wijesinghe',
    hallName: 'Hall 01',
    isOnline: false,
    status: 'SCHEDULED',
    changedRecently: false,
    change: null,
    ...overrides,
  }
}

function setup(classes: MyClass[], view: MyTimetable['view'] = 'HALLS') {
  storeSession({ ...makeSession(), user: manager })
  mockFetch((url) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    if (pathname === '/api/v1/me/timetable') {
      const start = mondayOf(searchParams.get('week') ?? sriLankaToday())
      const days = [0, 1, 2, 3, 4, 5, 6].map((i) => {
        const date = addDays(start, i)
        return { date, classes: classes.filter((c) => c.date === date) }
      })
      return jsonResponse({ view, weekStart: start, days, movedAway: [] })
    }
    if (pathname === '/api/v1/semesters') {
      return jsonResponse({
        items: [{ id: 's1', academicYear: '2026/2027', number: 1, startDate: addDays(monday, -70), endDate: addDays(monday, 70), status: 'ACTIVE' }],
        page: 1, pageSize: 100, total: 1,
      })
    }
    return jsonResponse(manager)
  })
}

describe('Hall Timetable', () => {
  it('shows the bookings of the managed halls and narrows the week to one hall', async () => {
    setup([
      makeClass({ subjectCode: 'IN2101', subjectName: 'Data Structures', hallName: 'Hall 01' }),
      makeClass({ subjectCode: 'IN2111', subjectName: 'Databases', hallName: 'Computer Lab 01', sessionType: 'LAB', startTime: '13:15:00', endTime: '15:15:00' }),
    ])
    const user = userEvent.setup()
    renderApp('/hall/timetable')

    expect(await screen.findByRole('heading', { level: 1, name: 'Hall Timetable' })).toBeInTheDocument()
    expect(await screen.findByText('IN2101 · Data Structures')).toBeInTheDocument()
    expect(screen.getByText('IN2111 · Databases')).toBeInTheDocument()
    expect(screen.getByText('Hall 01 · Lecture · IT 2024 Batch · Dr. Kasun Wijesinghe')).toBeInTheDocument()

    const hall = screen.getByRole('combobox', { name: /^Hall/ })
    expect(within(hall).getAllByRole('option').map((o) => o.textContent)).toEqual([
      'All halls',
      'Computer Lab 01',
      'Hall 01',
    ])

    await user.selectOptions(hall, 'Computer Lab 01')
    expect(screen.queryByText('IN2101 · Data Structures')).not.toBeInTheDocument()
    expect(screen.getByText('IN2111 · Databases')).toBeInTheDocument()

    await user.selectOptions(hall, '')
    expect(screen.getByText('IN2101 · Data Structures')).toBeInTheDocument()
  })

  it('marks a CA exam in the hall, apart from the lectures', async () => {
    setup([
      makeClass({ subjectCode: 'IN2101', subjectName: 'Data Structures', hallName: 'Hall 01' }),
      makeClass({
        subjectCode: 'IN2105',
        subjectName: 'Operating Systems',
        hallName: 'Lab 02',
        source: 'EXAM',
        sessionType: 'LAB',
        startTime: '10:15:00',
        endTime: '11:45:00',
      }),
    ])
    renderApp('/hall/timetable')

    const exam = (await screen.findByText('IN2105 · Operating Systems')).closest('article')!
    expect(exam).toHaveClass('tt-class-exam')
    expect(exam).toHaveTextContent('CA exam')
    expect(exam).not.toHaveTextContent('Exam class')

    const lecture = screen.getByText('IN2101 · Data Structures').closest('article')!
    expect(lecture).not.toHaveClass('tt-class-exam')
    expect(lecture).not.toHaveTextContent('CA exam')
  })

  it('explains when the account manages no building', async () => {
    setup([], 'NONE')
    renderApp('/hall/timetable')

    expect(await screen.findByRole('region', { name: 'No halls' })).toHaveTextContent('You do not manage any hall yet')
  })
})
