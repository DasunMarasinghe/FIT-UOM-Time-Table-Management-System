import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession, testUser } from '../../test/helpers'

const semesters = [
  { id: 's1', academicYear: '2026/2027', number: 1, startDate: '2026-10-19', endDate: '2027-02-05', weekPattern: 'WEEKLY', status: 'ACTIVE' },
  { id: 's2', academicYear: '2026/2027', number: 2, startDate: '2027-02-22', endDate: '2027-06-11', weekPattern: 'WEEKLY', status: 'DRAFT' },
  { id: 's3', academicYear: '2027/2028', number: 1, startDate: '2027-10-18', endDate: '2028-02-04', weekPattern: 'ODD_EVEN', status: 'DRAFT' },
]

const report = {
  sourceSemesterId: 's1',
  targetSemesterId: 's3',
  yearShift: 1,
  offeringsCopied: 3,
  allocationsCopied: 9,
  sessionsCopied: 2,
  classesCreated: 14,
  skipped: [{ kind: 'OFFERING', item: 'IN4101 · AI 2022 Batch', reason: 'No AI batch with intake 2023.' }],
  clashes: [{ sessionId: 'x1', item: 'IN2101 Monday 08:00', problems: ['Hall 01 is under maintenance.'] }],
}

const total = (n: number) => jsonResponse({ items: [], page: 1, pageSize: 1, total: n })

function setup({ targetOfferings = 0 } = {}) {
  storeSession({ ...makeSession(), user: { ...testUser, roles: ['Coordinator'] } })
  const requests: { method: string; path: string; search: string; body?: unknown }[] = []

  mockFetch((url, init) => {
    const { pathname, searchParams, search } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    requests.push({ method, path: pathname, search, body: init?.body ? JSON.parse(String(init.body)) : undefined })

    if (pathname === '/api/v1/semesters') return jsonResponse({ items: semesters, page: 1, pageSize: 100, total: 3 })
    if (pathname === '/api/v1/offerings') return total(searchParams.get('semesterId') === 's1' ? 3 : targetOfferings)
    if (pathname === '/api/v1/allocations') return total(9)
    if (pathname === '/api/v1/sessions') return total(2)
    if (pathname === '/api/v1/halls') return total(16)
    if (pathname === '/api/v1/semesters/s1/rollover') return jsonResponse(report)
    return jsonResponse({}, 404)
  })

  renderApp('/coordinator/rollover')
  return requests
}

describe('Semester Rollover page', () => {
  it('copies from the active semester into the next draft by default and previews the counts', async () => {
    setup()

    expect(await screen.findByRole('combobox', { name: 'Source semester' })).toHaveValue('s1')
    expect(screen.getByRole('combobox', { name: 'Target semester' })).toHaveValue('s2')

    await userEvent.click(screen.getByRole('button', { name: 'Preview Rollover' }))
    const table = await screen.findByRole('table', { name: 'Preview summary' })
    expect(within(table).getByRole('row', { name: /Subject offerings/ })).toHaveTextContent('3 offerings')
    expect(within(table).getByRole('row', { name: /Weekly sessions/ })).toHaveTextContent('2 sessions')
    expect(within(table).getByRole('row', { name: /Lecturer allocations/ })).toHaveTextContent('9 allocations')
    expect(within(table).getByRole('row', { name: /Halls and capacity/ })).toHaveTextContent('16 halls')
    expect(within(table).getByRole('row', { name: /Calendar and recurrence/ })).toHaveTextContent(
      'Apply target dates (22 Feb 2027 – 11 Jun 2027) and weekly pattern',
    )
  })

  it('will not copy into a target that already has offerings', async () => {
    setup({ targetOfferings: 4 })
    await userEvent.click(await screen.findByRole('button', { name: 'Preview Rollover' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('2026/2027 · Semester 2 already has 4 subject offerings.')
    expect(screen.getByRole('button', { name: 'Create draft timetable…' })).toBeDisabled()
  })

  it('runs the rollover and shows what was copied, skipped and clashes', async () => {
    const requests = setup()
    await userEvent.selectOptions(await screen.findByRole('combobox', { name: 'Target semester' }), 's3')
    await userEvent.click(screen.getByRole('button', { name: 'Preview Rollover' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Create draft timetable…' }))

    const dialog = screen.getByRole('dialog', { name: 'Confirm semester rollover' })
    expect(within(dialog).getByLabelText('Target semester')).toHaveValue('2027/2028 · Semester 1')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create draft timetable' }))

    expect(await screen.findByRole('dialog', { name: 'Draft timetable created' })).toHaveTextContent(
      '1 session clashes and needs fixing.',
    )
    expect(requests.find((r) => r.method === 'POST')).toMatchObject({
      path: '/api/v1/semesters/s1/rollover',
      body: { targetSemesterId: 's3' },
    })
    await userEvent.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText(/Copied 3 offerings, 9 allocations and 2 sessions, creating 14 classes/)).toBeInTheDocument()
    expect(screen.getByText(/IN2101 Monday 08:00: Hall 01 is under maintenance\./)).toBeInTheDocument()
    expect(screen.getByText(/IN4101 · AI 2022 Batch: No AI batch with intake 2023\./)).toBeInTheDocument()
    const result = screen.getByRole('region', { name: 'Rollover result' })
    expect(within(result).getByRole('link', { name: 'Clash Resolution' })).toHaveAttribute(
      'href',
      '/coordinator/problems?semesterId=s3',
    )
  })
})
