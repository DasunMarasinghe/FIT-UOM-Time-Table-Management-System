import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'

const startSemesters = [
  { id: 's1', academicYear: '2026/2027', number: 1, startDate: '2026-10-19', endDate: '2027-02-05', weekPattern: 'WEEKLY', status: 'ACTIVE' },
  { id: 's2', academicYear: '2026/2027', number: 2, startDate: '2027-02-22', endDate: '2027-06-11', weekPattern: 'ODD_EVEN', status: 'DRAFT' },
  { id: 's0', academicYear: '2025/2026', number: 2, startDate: '2026-03-02', endDate: '2026-06-26', weekPattern: 'WEEKLY', status: 'CLOSED' },
]

const s1Events = [
  { id: 'e1', semesterId: 's1', startsOn: '2026-11-24', endsOn: '2026-11-24', type: 'HOLIDAY', name: 'Il Full Moon Poya' },
  { id: 'e2', semesterId: 's1', startsOn: '2027-01-25', endsOn: '2027-02-05', type: 'EXAM_WEEK', name: 'End-semester exams' },
]

const paged = (items: unknown[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

function setup({ activationError = false } = {}) {
  storeSession(makeSession())
  const semesters = [...startSemesters]
  const events = [...s1Events]
  const requests: { method: string; path: string; body?: Record<string, unknown> }[] = []

  mockFetch((url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    const body = init?.body ? (JSON.parse(String(init.body)) as Record<string, unknown>) : undefined
    requests.push({ method, path: pathname, body })

    if (pathname === '/api/v1/semesters/s1/teaching-weeks') {
      return jsonResponse(Array.from({ length: 15 }, (_, i) => ({ number: i + 1 })))
    }
    if (pathname === '/api/v1/semesters' && method === 'GET') return paged(semesters)
    if (pathname === '/api/v1/semesters' && method === 'POST') {
      const created = { id: 's-new', ...body } as (typeof semesters)[number]
      semesters.push(created)
      return jsonResponse(created, 201)
    }
    if (pathname.startsWith('/api/v1/semesters/') && method === 'PUT') {
      if (activationError) {
        return jsonResponse(
          { title: 'Conflict', code: 'ANOTHER_SEMESTER_ACTIVE', detail: '2026/2027 Semester 1 is already active.' },
          409,
        )
      }
      const i = semesters.findIndex((s) => pathname.endsWith(s.id))
      semesters[i] = { ...semesters[i], ...(body as object) }
      return jsonResponse(semesters[i])
    }
    if (pathname === '/api/v1/calendar-events' && method === 'GET') {
      return paged(events.filter((e) => e.semesterId === searchParams.get('semesterId')))
    }
    if (pathname === '/api/v1/calendar-events' && method === 'POST') {
      const created = { id: 'e-new', ...body } as (typeof events)[number]
      events.push(created)
      return jsonResponse(created, 201)
    }
    return jsonResponse({}, 404)
  })

  renderApp('/admin/calendar')
  return requests
}

afterEach(() => {
  vi.restoreAllMocks()
})

describe('Academic Calendar page', () => {
  it('shows the active semester, its teaching weeks and every semester', async () => {
    setup()

    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(summary).toHaveTextContent('2026/2027Academic year')
    expect(summary).toHaveTextContent('Semester 1Active semester')
    expect(summary).toHaveTextContent('15Teaching weeks')

    const s1 = screen.getByRole('row', { name: /2026\/2027 · Semester 1/ })
    expect(s1).toHaveTextContent('19 Oct 2026')
    expect(s1).toHaveTextContent('05 Feb 2027')
    expect(s1).toHaveTextContent('Weekly · Mon–Fri')
    expect(s1).toHaveTextContent('Active')
    expect(screen.getByRole('row', { name: /Semester 2 22 Feb/ })).toHaveTextContent('Odd and even weeks')
    expect(screen.getByRole('button', { name: 'View 2025/2026 · Semester 2' })).toBeInTheDocument()
  })

  it("lists the active semester's non-teaching dates and adds a one-day holiday", async () => {
    const requests = setup()

    const table = await screen.findByRole('table', { name: 'Non-teaching dates' })
    expect(within(table).getByRole('row', { name: /Il Full Moon Poya/ })).toHaveTextContent('Holiday')
    expect(within(table).getByRole('row', { name: /End-semester exams/ })).toHaveTextContent('Exam week')

    await userEvent.click(screen.getByRole('button', { name: '+ Add Date' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage non-teaching date' })
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Unduvap Poya')
    await userEvent.type(within(dialog).getByLabelText('First date'), '2027-03-01')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save date' }))
    expect(within(dialog).getByText('Choose a date from 19 Oct 2026 to 05 Feb 2027.')).toBeInTheDocument()

    await userEvent.clear(within(dialog).getByLabelText('First date'))
    await userEvent.type(within(dialog).getByLabelText('First date'), '2026-12-23')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save date' }))

    expect(await screen.findByRole('dialog', { name: 'Date saved' })).toBeInTheDocument()
    expect(requests.find((r) => r.method === 'POST')?.body).toEqual({
      semesterId: 's1', name: 'Unduvap Poya', type: 'HOLIDAY', startsOn: '2026-12-23', endsOn: '2026-12-23',
    })
  })

  it('shows a closed semester read-only, without adding dates', async () => {
    setup()
    await screen.findByRole('table', { name: 'Semesters' })

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Semester for non-teaching dates' }), 's0')
    await waitFor(() => expect(screen.queryByRole('button', { name: '+ Add Date' })).not.toBeInTheDocument())

    await userEvent.click(screen.getByRole('button', { name: 'View 2025/2026 · Semester 2' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage semester' })
    expect(within(dialog).getByLabelText('Start date')).toBeDisabled()
    expect(within(dialog).queryByRole('button', { name: 'Save semester' })).not.toBeInTheDocument()
  })

  it('adds a draft semester', async () => {
    const requests = setup()
    await screen.findByRole('table', { name: 'Semesters' })

    await userEvent.click(screen.getByRole('button', { name: '+ Add Semester' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage semester' })
    const year = within(dialog).getByLabelText('Academic year')
    await userEvent.clear(year)
    await userEvent.type(year, '2027/2029')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save semester' }))
    expect(within(dialog).getByText('Use two consecutive years, e.g. 2026/2027.')).toBeInTheDocument()

    await userEvent.clear(year)
    await userEvent.type(year, '2027/2028')
    await userEvent.type(within(dialog).getByLabelText('Start date'), '2027-10-18')
    await userEvent.type(within(dialog).getByLabelText('End date'), '2028-02-04')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save semester' }))

    expect(await screen.findByRole('dialog', { name: 'Semester saved' })).toHaveTextContent(
      '2027/2028 · Semester 1 is saved. It stays a draft until it is made active.',
    )
    expect(requests.find((r) => r.method === 'POST')?.body).toEqual({
      academicYear: '2027/2028', number: 1, startDate: '2027-10-18', endDate: '2028-02-04', weekPattern: 'WEEKLY', status: 'DRAFT',
    })
  })

  it('explains why a semester cannot be made active', async () => {
    setup({ activationError: true })
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    await screen.findByRole('table', { name: 'Semesters' })

    await userEvent.click(screen.getByRole('button', { name: 'Edit 2026/2027 · Semester 2' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage semester' })
    await userEvent.selectOptions(within(dialog).getByLabelText('Status'), 'ACTIVE')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save semester' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('2026/2027 Semester 1 is already active.')
  })
})
