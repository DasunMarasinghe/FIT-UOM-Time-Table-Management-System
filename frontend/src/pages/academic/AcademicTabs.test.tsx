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

const startProgrammes = [
  { id: 'p-it', code: 'IT', name: 'BSc (Hons) Information Technology', departmentId: 'd-it', departmentCode: 'IT', status: 'ACTIVE' },
  { id: 'p-ai', code: 'AI', name: 'BSc (Hons) Artificial Intelligence', departmentId: 'd-cm', departmentCode: 'CM', status: 'INACTIVE' },
]

const startBatches = [
  { id: 'b-22', name: 'IT 2022 Batch', degreeProgrammeId: 'p-it', degreeProgrammeCode: 'IT', intakeYear: 2022, size: 105 },
  { id: 'b-24', name: 'IT 2024 Batch', degreeProgrammeId: 'p-it', degreeProgrammeCode: 'IT', intakeYear: 2024, size: 120 },
]

const paged = (items: unknown[]) => jsonResponse({ items, page: 1, pageSize: 100, total: items.length })

function setup(path: string) {
  storeSession(makeSession())
  const programmes = [...startProgrammes]
  const batches = [...startBatches]
  const requests: { method: string; path: string; body?: Record<string, unknown> }[] = []

  mockFetch((url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')
    const method = init?.method ?? 'GET'
    const body = init?.body ? (JSON.parse(String(init.body)) as Record<string, unknown>) : undefined
    requests.push({ method, path: pathname, body })

    if (pathname === '/api/v1/departments') return paged(departments)
    if (pathname === '/api/v1/semesters') return paged(semesters)

    if (pathname === '/api/v1/programmes' && method === 'GET') {
      const status = searchParams.get('status')
      return paged(programmes.filter((p) => !status || p.status === status))
    }
    if (pathname.startsWith('/api/v1/programmes/') && method === 'PUT') {
      const i = programmes.findIndex((p) => pathname.endsWith(p.id))
      programmes[i] = { ...programmes[i], ...(body as object) }
      return jsonResponse(programmes[i])
    }

    if (pathname === '/api/v1/batches' && method === 'GET') {
      const programme = searchParams.get('degreeProgrammeId')
      return paged(batches.filter((b) => !programme || b.degreeProgrammeId === programme))
    }
    if (pathname === '/api/v1/batches' && method === 'POST') {
      if (batches.some((b) => b.degreeProgrammeId === body!.degreeProgrammeId && b.intakeYear === body!.intakeYear)) {
        return jsonResponse({ title: 'Duplicate', code: 'DUPLICATE', detail: 'Already exists.' }, 409)
      }
      const created = { id: 'b-new', degreeProgrammeCode: 'IT', ...body } as (typeof batches)[number]
      batches.push(created)
      return jsonResponse(created, 201)
    }
    if (pathname.startsWith('/api/v1/batches/') && method === 'DELETE') {
      return jsonResponse({ title: 'Record is in use', code: 'IN_USE', detail: 'IT 2024 Batch has 3 offerings.' }, 409)
    }
    return jsonResponse({}, 404)
  })

  renderApp(path)
  return requests
}

describe('Batches tab', () => {
  it('shows each batch with its programme, year of study and size', async () => {
    setup('/admin/academic-data?tab=batches')

    expect(await screen.findByRole('heading', { name: 'Student Batches', level: 1 })).toBeInTheDocument()
    const row = await screen.findByRole('row', { name: /IT 2024 Batch/ })
    expect(row).toHaveTextContent('BSc (Hons) Information Technology')
    await waitFor(() => expect(row).toHaveTextContent('Year 2'))
    expect(row).toHaveTextContent('120 students')
    expect(screen.getByRole('row', { name: /IT 2022 Batch/ })).toHaveTextContent('Year 4')
  })

  it('filters by year of study', async () => {
    setup('/admin/academic-data?tab=batches')
    await screen.findByRole('row', { name: /IT 2024 Batch/ })
    await waitFor(() => expect(screen.getByRole('combobox', { name: 'Year of study' })).toBeEnabled())

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Year of study' }), '4')

    expect(screen.queryByRole('row', { name: /IT 2024 Batch/ })).not.toBeInTheDocument()
    expect(screen.getByRole('row', { name: /IT 2022 Batch/ })).toBeInTheDocument()
  })

  it('adds a batch, and explains a second batch for the same intake', async () => {
    const requests = setup('/admin/academic-data?tab=batches')
    await screen.findByRole('row', { name: /IT 2024 Batch/ })

    async function fill(year: string) {
      await userEvent.click(screen.getByRole('button', { name: '+ Add Batch' }))
      const dialog = screen.getByRole('dialog', { name: 'Manage student batch' })
      await waitFor(() => expect(within(dialog).getAllByRole('option').length).toBeGreaterThan(1))
      await userEvent.type(within(dialog).getByLabelText('Batch'), `IT ${year} Batch`)
      await userEvent.selectOptions(within(dialog).getByLabelText('Degree programme'), 'p-it')
      await userEvent.type(within(dialog).getByLabelText('Intake year'), year)
      await userEvent.type(within(dialog).getByLabelText('Batch size'), '100')
      await userEvent.click(within(dialog).getByRole('button', { name: 'Save batch' }))
      return dialog
    }

    await fill('2026')
    expect(await screen.findByRole('dialog', { name: 'Batch saved' })).toHaveTextContent('IT 2026 Batch is added.')
    expect(requests.find((r) => r.method === 'POST')?.body).toEqual({
      name: 'IT 2026 Batch', degreeProgrammeId: 'p-it', intakeYear: 2026, size: 100,
    })
    await userEvent.click(screen.getByRole('button', { name: 'Continue' }))

    const second = await fill('2024')
    expect(
      await within(second).findByText('This programme already has a batch for this intake year.'),
    ).toBeInTheDocument()
  })

  it('shows why a batch in use cannot be deleted', async () => {
    setup('/admin/academic-data?tab=batches')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit batch IT 2024 Batch' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage student batch' })

    const confirm = window.confirm
    window.confirm = () => true
    await userEvent.click(within(dialog).getByRole('button', { name: 'Delete batch' }))
    window.confirm = confirm

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('IT 2024 Batch has 3 offerings.')
  })
})

describe('Degree Programmes tab', () => {
  it('lists programmes with department and status, and filters by status', async () => {
    setup('/admin/academic-data?tab=programmes')

    expect(await screen.findByRole('heading', { name: 'Degree Programmes', level: 1 })).toBeInTheDocument()
    const it = await screen.findByRole('row', { name: /BSc \(Hons\) Information Technology/ })
    await waitFor(() => expect(it).toHaveTextContent('Information Technology'))
    expect(it).toHaveTextContent('Active')
    expect(screen.getByRole('row', { name: /Artificial Intelligence/ })).toHaveTextContent('Inactive')

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Status' }), 'ACTIVE')
    await waitFor(() =>
      expect(screen.queryByRole('row', { name: /Artificial Intelligence/ })).not.toBeInTheDocument(),
    )
  })

  it('edits a programme status', async () => {
    const requests = setup('/admin/academic-data?tab=programmes')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit programme AI' }))
    const dialog = screen.getByRole('dialog', { name: 'Manage degree programme' })
    expect(within(dialog).getByLabelText('Programme code')).toHaveValue('AI')

    await userEvent.selectOptions(within(dialog).getByLabelText('Status'), 'ACTIVE')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save programme' }))

    expect(await screen.findByRole('dialog', { name: 'Programme saved' })).toBeInTheDocument()
    expect(requests.find((r) => r.method === 'PUT')).toMatchObject({
      path: '/api/v1/programmes/p-ai',
      body: { code: 'AI', status: 'ACTIVE', departmentId: 'd-cm' },
    })
  })
})
