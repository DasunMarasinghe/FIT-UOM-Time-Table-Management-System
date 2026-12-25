import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { MyClass, MyTimetable } from '../../services/meService'
import { addDays, mondayOf, shortDate, sriLankaToday } from '../student/studentDates'

// Screen 32: Hall Relocation Assistant.

const manager: User = { id: 'hm-1', email: 'halls@uom.example', fullName: 'Hall Manager', roles: ['HallManager'] }

const today = sriLankaToday()

// The classes are at 23:00 today. Pin the clock (Date only, timers stay real) to 08:00 Sri Lanka
// time, so they have not started yet whenever the tests run. test/setup.ts restores it.
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(`${today}T08:00:00+05:30`))
})

function makeClass(overrides: Partial<MyClass>): MyClass {
  return {
    occurrenceId: crypto.randomUUID(),
    date: today,
    // Late in the day, so it has not started at the pinned time (08:00).
    startTime: '23:00:00',
    endTime: '23:59:00',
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

const suggestion = (hallId: string, hallName: string, spare: number, sameBuilding = false) => ({
  hallId, hallName, buildingId: 'b1', buildingName: 'Building A', hallType: 'LECTURE_HALL',
  capacity: 100 + spare, spareSeats: spare, sameBuildingAsPreviousClass: sameBuilding, bookingsThatDay: 0,
})

interface Options {
  classes?: MyClass[]
  suggestions?: unknown[]
  view?: MyTimetable['view']
  relocate?: Response
}

function setup(options: Options = {}) {
  storeSession({ ...makeSession(), user: manager })
  const calls: { path: string; query: URLSearchParams; method: string; body: unknown }[] = []
  const classes = options.classes ?? [makeClass({ occurrenceId: 'o1' })]
  mockFetch(async (url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    calls.push({ path: pathname, query: searchParams, method, body: init?.body ? JSON.parse(String(init.body)) : null })

    if (pathname === '/api/v1/me/timetable') {
      const start = mondayOf(searchParams.get('week') ?? today)
      const days = [0, 1, 2, 3, 4, 5, 6].map((i) => {
        const date = addDays(start, i)
        return { date, classes: classes.filter((c) => c.date === date) }
      })
      return jsonResponse({ view: options.view ?? 'HALLS', weekStart: start, days, movedAway: [] })
    }
    if (pathname === '/api/v1/halls/suggestions') {
      return jsonResponse(options.suggestions ?? [suggestion('h1', 'Hall 01', 10), suggestion('h2', 'Hall 02', 40, true), suggestion('h3', 'Hall 03', 90)])
    }
    if (pathname.endsWith('/relocate') && method === 'POST') return options.relocate ?? jsonResponse({ change: {} })
    return jsonResponse(manager)
  })
  return { calls }
}

const openFor = (code: string, startTime = '23:00') =>
  screen.findByRole('button', { name: `Relocate ${code} on ${shortDate(today)}, ${startTime}` })

describe('Hall Relocation Assistant', () => {
  it('lists only the classes that can still move, and filters them by hall', async () => {
    setup({
      classes: [
        makeClass({ subjectCode: 'IN2101', hallName: 'Hall 01' }),
        makeClass({ subjectCode: 'IN2111', hallName: 'Computer Lab 01', sessionType: 'LAB' }),
        makeClass({ subjectCode: 'IN2121', status: 'CANCELLED' }),
        makeClass({ subjectCode: 'IN2131', startTime: '00:01:00', endTime: '00:02:00' }), // already started
      ],
    })
    const user = userEvent.setup()
    renderApp('/hall/relocation')

    const table = await screen.findByRole('table', { name: 'Classes that can move' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(2)
    expect(table).not.toHaveTextContent('IN2121')
    expect(table).not.toHaveTextContent('IN2131')

    await user.selectOptions(screen.getByRole('combobox', { name: /^Hall/ }), 'Computer Lab 01')
    expect(within(screen.getByRole('table', { name: 'Classes that can move' })).getAllByRole('row').slice(1)).toHaveLength(1)
  })

  it('suggests other halls best first and moves the class', async () => {
    const { calls } = setup()
    const user = userEvent.setup()
    renderApp('/hall/relocation')

    await user.click(await openFor('IN2101'))
    const dialog = screen.getByRole('dialog', { name: 'Confirm relocation' })

    const hall = await within(dialog).findByLabelText('New hall')
    await within(dialog).findByRole('option', { name: 'Hall 02 · Building A' })
    // The class's own hall is not offered, and the best fit is chosen first.
    expect(within(hall).getAllByRole('option').map((o) => o.textContent)).toEqual([
      'Hall 02 · Building A',
      'Hall 03 · Building A',
    ])
    expect(hall).toHaveValue('h2')
    expect(within(dialog).getByText('140 seats, 40 spare, same building as the previous class.')).toBeInTheDocument()
    expect((within(dialog).getByLabelText('Time') as HTMLInputElement).value).toContain('23:00–23:59 (unchanged)')

    const asked = calls.find((c) => c.path === '/api/v1/halls/suggestions')!
    const sent = ['date', 'start', 'end', 'batchId', 'sessionType', 'excludeOccurrenceId'].map((k) => asked.query.get(k))
    expect(sent).toEqual([today, '23:00', '23:59', 'batch-1', 'LECTURE', 'o1'])

    // A reason is needed.
    await user.click(within(dialog).getByRole('button', { name: 'Confirm relocation' }))
    expect(within(dialog).getByText('Give a reason; students and the lecturer will see it.')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST')).toBe(false)

    await user.type(within(dialog).getByLabelText('Reason'), 'Projector is being repaired')
    await user.click(within(dialog).getByRole('button', { name: 'Confirm relocation' }))

    expect(await screen.findByText(/Moved IN2101 on .*, 23:00, from Hall 01 to Hall 02\./)).toBeInTheDocument()
    const post = calls.find((c) => c.method === 'POST')!
    expect(post.path).toBe('/api/v1/occurrences/o1/relocate')
    expect(post.body).toEqual({ hallId: 'h2', reason: 'Projector is being repaired' })
  })

  it('shows why the hall could not be taken', async () => {
    setup({
      relocate: jsonResponse(
        {
          status: 409, code: 'HALL_CLASH', title: 'Timetable clash',
          detail: 'Hall 02 is booked for IN2103, Mon 18 Jan, 23:00–23:59.',
          clashes: [{ code: 'HALL_CLASH', message: 'Hall 02 is booked for IN2103, Mon 18 Jan, 23:00–23:59.', date: today }],
          warnings: [],
        },
        409,
      ),
    })
    const user = userEvent.setup()
    renderApp('/hall/relocation')

    await user.click(await openFor('IN2101'))
    const dialog = screen.getByRole('dialog', { name: 'Confirm relocation' })
    await within(dialog).findByRole('option', { name: 'Hall 02 · Building A' })
    await user.type(within(dialog).getByLabelText('Reason'), 'Repairs')
    await user.click(within(dialog).getByRole('button', { name: 'Confirm relocation' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Hall 02 is booked for IN2103')
  })

  it('says so when no other hall is free', async () => {
    setup({ suggestions: [suggestion('h1', 'Hall 01', 10)] })
    const user = userEvent.setup()
    renderApp('/hall/relocation')

    await user.click(await openFor('IN2101'))
    const dialog = screen.getByRole('dialog', { name: 'Confirm relocation' })

    expect(await within(dialog).findByText(/No other hall is big enough, open and free at this time/)).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Confirm relocation' })).toBeDisabled()
  })

  it('explains when the account manages no building, and has a menu entry', async () => {
    setup({ view: 'NONE' })
    renderApp('/hall/relocation')

    expect(await screen.findByRole('region', { name: 'No halls' })).toHaveTextContent('You do not manage any hall yet')
    expect(within(screen.getByRole('navigation')).getByRole('link', { name: 'Relocation Assistant' })).toBeInTheDocument()
  })
})
