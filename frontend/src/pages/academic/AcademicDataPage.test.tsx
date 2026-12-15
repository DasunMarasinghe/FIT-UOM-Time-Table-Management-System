import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'

const departments = [
  { id: 'd-it', code: 'IT', name: 'Information Technology' },
  { id: 'd-cm', code: 'CM', name: 'Computational Mathematics' },
]

const semesters = [
  { id: 's1', academicYear: '2026/2027', number: 1, startDate: '2026-09-07', endDate: '2027-01-29', status: 'ACTIVE' },
]

const startSubjects = [
  { id: 'sub-1', code: 'IN2101', name: 'Object Oriented Programming', departmentId: 'd-it', departmentCode: 'IT', credits: 3, weeklyHours: 4 },
  { id: 'sub-2', code: 'CM2101', name: 'Statistics', departmentId: 'd-cm', departmentCode: 'CM', credits: 2, weeklyHours: 2 },
]

const offerings = [
  { id: 'o1', semesterId: 's1', subjectCode: 'IN2101', subjectName: 'OOP', batchId: 'b1', batchName: 'IT 2024', expectedStudents: 80 },
  { id: 'o2', semesterId: 's1', subjectCode: 'IN2101', subjectName: 'OOP', batchId: 'b2', batchName: 'ITM 2024', expectedStudents: 40 },
]

const paged = (items: unknown[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

function setup() {
  storeSession(makeSession())
  const subjects = [...startSubjects]
  const fetchMock = mockFetch((url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'

    if (pathname === '/api/v1/departments') return paged(departments)
    if (pathname === '/api/v1/semesters') return paged(semesters)
    if (pathname === '/api/v1/offerings') return paged(offerings)
    if (pathname === '/api/v1/subjects' && method === 'POST') {
      const body = JSON.parse(String(init!.body)) as Record<string, unknown>
      if (subjects.some((s) => s.code === body.code)) {
        return jsonResponse({ title: 'Duplicate', code: 'DUPLICATE', detail: 'Already exists.' }, 409)
      }
      const created = { id: 'sub-new', departmentCode: 'IT', ...body } as (typeof subjects)[number]
      subjects.push(created)
      return jsonResponse(created, 201)
    }
    if (pathname === '/api/v1/subjects') {
      const dept = searchParams.get('departmentId')
      return paged(subjects.filter((s) => !dept || s.departmentId === dept))
    }
    return jsonResponse({}, 404)
  })
  renderApp('/admin/academic-data')
  return fetchMock
}

describe('Academic Data page', () => {
  it('lists subjects with their department and expected size in the active semester', async () => {
    setup()

    const table = await screen.findByRole('table', { name: 'Subjects' })
    const oop = within(table).getByRole('row', { name: /IN2101/ })
    expect(oop).toHaveTextContent('Information Technology')
    await waitFor(() => expect(oop).toHaveTextContent('120 students'))
    expect(within(table).getByRole('row', { name: /CM2101/ })).toHaveTextContent('Not offered')
  })

  it('filters by department on the server', async () => {
    const fetchMock = setup()
    await screen.findByRole('table', { name: 'Subjects' })

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Department' }), 'd-cm')

    await waitFor(() =>
      expect(screen.queryByRole('row', { name: /IN2101/ })).not.toBeInTheDocument(),
    )
    expect(fetchMock.mock.calls.some(([u]) => String(u).includes('departmentId=d-cm'))).toBe(true)
  })

  it('checks the code before saving, then adds the subject', async () => {
    setup()
    await screen.findByRole('table', { name: 'Subjects' })

    await userEvent.click(screen.getByRole('button', { name: '+ Add Subject' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage subject' })
    await userEvent.type(within(dialog).getByLabelText('Subject code'), 'bad')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save subject' }))
    expect(within(dialog).getByText(/two capital letters and four digits/)).toBeInTheDocument()

    const code = within(dialog).getByLabelText('Subject code')
    await userEvent.clear(code)
    await userEvent.type(code, 'in2199')
    await userEvent.type(within(dialog).getByLabelText('Subject name'), 'Cloud Computing')
    await userEvent.selectOptions(within(dialog).getByLabelText('Department'), 'd-it')
    await userEvent.type(within(dialog).getByLabelText('Credits'), '3')
    await userEvent.type(within(dialog).getByLabelText('Weekly hours'), '3')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save subject' }))

    expect(await screen.findByRole('dialog', { name: 'Subject saved' })).toHaveTextContent(
      'IN2199 Cloud Computing is added.',
    )
    expect(await screen.findByRole('row', { name: /IN2199/ })).toBeInTheDocument()
  })

  it('shows a used code next to the code field', async () => {
    setup()
    await screen.findByRole('table', { name: 'Subjects' })

    await userEvent.click(screen.getByRole('button', { name: 'Edit IN2101' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage subject' })
    expect(within(dialog).getByLabelText('Subject code')).toHaveValue('IN2101')

    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    await userEvent.click(screen.getByRole('button', { name: '+ Add Subject' }))
    const add = screen.getByRole('dialog', { name: 'Manage subject' })
    await userEvent.type(within(add).getByLabelText('Subject code'), 'CM2101')
    await userEvent.type(within(add).getByLabelText('Subject name'), 'Copy')
    await userEvent.selectOptions(within(add).getByLabelText('Department'), 'd-cm')
    await userEvent.type(within(add).getByLabelText('Credits'), '2')
    await userEvent.type(within(add).getByLabelText('Weekly hours'), '2')
    await userEvent.click(within(add).getByRole('button', { name: 'Save subject' }))

    expect(await within(add).findByText('Subject code CM2101 is already used.')).toBeInTheDocument()
  })
})
