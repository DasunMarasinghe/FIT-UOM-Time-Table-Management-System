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
import type { UserListItem } from '../../services/usersService'

const batches = [
  { id: 'b-it-2024', name: 'IT 2024 Batch', degreeProgrammeCode: 'IT', intakeYear: 2024 },
  { id: 'b-ai-2025', name: 'AI 2025 Batch', degreeProgrammeCode: 'AI', intakeYear: 2025 },
]

const lecturers = [
  { id: 'l-1', fullName: 'Nadeesha Perera', title: 'Dr.', userId: null },
  { id: 'l-2', fullName: 'Tharindu Silva', title: 'Mr.', userId: 'someone-else' },
]

const existing: UserListItem[] = [
  {
    id: 'u1', email: 'admin@uom.example', fullName: 'System Administrator',
    roles: ['Admin'], batchId: null, batchName: null, indexNumber: null, isActive: true,
    lecturerId: null, lecturerName: null,
  },
  {
    id: 'u2', email: 'student@uom.example', fullName: 'Sample Student',
    roles: ['Student'], batchId: 'b-it-2024', batchName: 'IT 2024 Batch', indexNumber: '244087I', isActive: true,
    lecturerId: null, lecturerName: null,
  },
]

type CreateHandler = (body: Record<string, unknown>) => Response
type ChangeHandler = (method: string, path: string, body: Record<string, unknown> | null) => Response | undefined

function setup({
  user = testUser,
  accounts = existing,
  onCreate,
  onChange,
}: { accounts?: UserListItem[]; user?: User; onCreate?: CreateHandler; onChange?: ChangeHandler } = {}) {
  storeSession({ ...makeSession(), user })
  let users = [...accounts]

  const fetchMock = mockFetch((url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')

    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/lecturers') return jsonResponse({ items: lecturers, total: lecturers.length })
    if (pathname === '/api/v1/batches') return jsonResponse({ items: batches, total: batches.length })
    if (pathname === '/api/v1/users' && init?.method === 'POST') {
      const body = JSON.parse(String(init.body)) as Record<string, unknown>
      if (onCreate) return onCreate(body)
      const created: UserListItem = {
        id: 'new', email: String(body.email), fullName: String(body.fullName),
        roles: body.roles as string[], batchId: body.batchId as string | null,
        batchName: batches.find((b) => b.id === body.batchId)?.name ?? null,
        indexNumber: body.indexNumber as string | null, isActive: true,
        lecturerId: body.lecturerId as string | null, lecturerName: null,
      }
      users.push(created)
      return jsonResponse(created, 201)
    }
    const [, id, part] = /^\/api\/v1\/users\/([^/]+)(\/active|\/lecturer)?$/.exec(pathname) ?? []
    if (id) {
      const body = init?.body ? (JSON.parse(String(init.body)) as Record<string, unknown>) : null
      const answer = onChange?.(init!.method!, pathname, body)
      if (answer) return answer
      if (init?.method === 'DELETE') {
        users = users.filter((u) => u.id !== id)
        return new Response(null, { status: 204 })
      }
      users = users.map((u) =>
        u.id !== id
          ? u
          : part === '/active'
            ? { ...u, isActive: Boolean(body?.active) }
            : { ...u, ...(body as Partial<UserListItem>) },
      )
      return jsonResponse(users.find((u) => u.id === id))
    }
    if (pathname === '/api/v1/users') {
      const role = searchParams.get('role')
      const items = users.filter((u) => !role || u.roles.includes(role))
      const page = Number(searchParams.get('page') ?? 1)
      const pageSize = Number(searchParams.get('pageSize') ?? 100)
      const start = (page - 1) * pageSize
      return jsonResponse({ items: items.slice(start, start + pageSize), page, pageSize, total: items.length })
    }
    return jsonResponse({}, 404)
  })

  return fetchMock
}

async function fillStudentForm(user: ReturnType<typeof userEvent.setup>, password = 'Student123') {
  await user.click(screen.getByRole('button', { name: 'Add student' }))
  const form = screen.getByRole('region', { name: 'Add a student' })
  await user.type(within(form).getByLabelText('Full name'), 'Kamal Perera')
  await user.type(within(form).getByLabelText('Email'), 'kamal25@uom.lk')
  await within(form).findByRole('option', { name: 'AI 2025 Batch' })
  await user.selectOptions(within(form).getByLabelText('Batch'), 'AI 2025 Batch')
  await user.type(within(form).getByLabelText('Password'), password)
  await user.type(within(form).getByLabelText('Confirm password'), password)
  return form
}

describe('Users & Access', () => {
  it('pages accounts and returns to the first page for a new sort', async () => {
    const accounts = Array.from({ length: 11 }, (_, i) => ({
      ...existing[1], id: String(i), fullName: 'Student ' + (i + 1),
    }))
    const requests = setup({ accounts })
    const user = userEvent.setup()
    renderApp('/admin/users')
    await user.click(await screen.findByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Student 11')).toBeInTheDocument()
    expect(screen.queryByText('Student 1')).not.toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Sort by'), 'index')
    expect(await screen.findByText('Student 1')).toBeInTheDocument()
    expect(requests.mock.calls.at(-1)?.[0]).toContain('page=1&sort=index')
  })

  it('distinguishes required student details from the optional index number', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await user.click(await screen.findByRole('button', { name: 'Add student' }))
    for (const label of ['Full name', 'Email', 'Batch', 'Password', 'Confirm password']) {
      expect(await screen.findByLabelText(label)).toBeRequired()
    }
    expect(screen.getByLabelText('Index number')).not.toBeRequired()
  })

  it('lists the accounts with their role and batch', async () => {
    setup()
    renderApp('/admin/users')

    expect(screen.getByRole('heading', { name: 'Users & Access' })).toBeInTheDocument()
    const table = await screen.findByRole('table')
    const row = within(table).getByText('Sample Student').closest('tr')!
    expect(within(row).getByText('student@uom.example')).toBeInTheDocument()
    expect(within(row).getByText('Student')).toBeInTheDocument()
    expect(within(row).getByText('IT 2024 Batch')).toBeInTheDocument()
    expect(screen.getByText('2 accounts')).toBeInTheDocument()
  })

  it('filters the list by role', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await user.selectOptions(screen.getByLabelText('Role'), 'Student')

    await waitFor(() => expect(screen.queryByText('System Administrator')).not.toBeInTheDocument())
    expect(screen.getByText('Sample Student')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([u]) => String(u).includes('role=Student'))).toBe(true)
  })

  it('creates a student, sends the right data and shows them in the list', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await fillStudentForm(user)
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(
      await screen.findByText('Kamal Perera can now sign in with kamal25@uom.lk.'),
    ).toBeInTheDocument()
    expect(await screen.findByText('Kamal Perera')).toBeInTheDocument()
    expect(screen.getByText('AI 2025 Batch')).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Add a student' })).not.toBeInTheDocument()

    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect(JSON.parse(String(post[1]!.body))).toEqual({
      fullName: 'Kamal Perera',
      email: 'kamal25@uom.lk',
      roles: ['Student'],
      batchId: 'b-ai-2025',
      indexNumber: null,
      lecturerId: null,
      password: 'Student123',
    })
  })

  it('checks the form before sending it', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await user.click(screen.getByRole('button', { name: 'Add student' }))
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(screen.getByText('Enter the full name.')).toBeInTheDocument()
    expect(screen.getByText("Choose the student's batch.")).toBeInTheDocument()
    expect(screen.getByLabelText('Full name')).toHaveAttribute('aria-invalid', 'true')
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
  })

  it('says when the passwords do not match', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await fillStudentForm(user)
    await user.type(screen.getByLabelText('Confirm password'), 'x')
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(screen.getByText('The passwords do not match.')).toBeInTheDocument()
  })

  it('shows the server password rules', async () => {
    setup({
      onCreate: () =>
        jsonResponse(
          {
            code: 'VALIDATION',
            errors: { password: ['Passwords must have at least one digit (\'0\'-\'9\').'] },
          },
          400,
        ),
    })
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await fillStudentForm(user, 'Studentabc')
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(await screen.findByText(/must have at least one digit/)).toBeInTheDocument()
    expect(screen.getByLabelText('Password')).toHaveAttribute('aria-invalid', 'true')
  })

  it('shows when the email is already used', async () => {
    setup({
      onCreate: () =>
        jsonResponse(
          { code: 'DUPLICATE', detail: 'An account with the email kamal25@uom.lk already exists.' },
          409,
        ),
    })
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await fillStudentForm(user)
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(await screen.findAllByText(/already exists/)).not.toHaveLength(0)
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
  })

  it('hides the batch field for staff roles', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await user.click(screen.getByRole('button', { name: 'Add student' }))
    const form = screen.getByRole('region', { name: 'Add a student' })
    await user.click(within(form).getByRole('checkbox', { name: 'Lecturer' }))

    expect(screen.getByRole('heading', { name: 'Add an account' })).toBeInTheDocument()
    expect(screen.queryByLabelText('Batch')).not.toBeInTheDocument()
  })

  it('asks for the batch of a student representative and sends it', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')

    await user.click(screen.getByRole('button', { name: 'Add student' }))
    const form = screen.getByRole('region', { name: 'Add a student' })
    await user.click(within(form).getByRole('checkbox', { name: 'Student representative' }))
    await user.type(within(form).getByLabelText('Full name'), 'Nimali Rep')
    await user.type(within(form).getByLabelText('Email'), 'rep24@uom.lk')
    await user.type(within(form).getByLabelText('Password'), 'Student123')
    await user.type(within(form).getByLabelText('Confirm password'), 'Student123')
    await user.click(screen.getByRole('button', { name: 'Create account' }))
    expect(screen.getByText("Choose the student's batch.")).toBeInTheDocument()

    await user.selectOptions(within(form).getByLabelText('Batch'), 'IT 2024 Batch')
    await user.type(within(form).getByLabelText('Index number'), '12')
    await user.click(screen.getByRole('button', { name: 'Create account' }))
    expect(screen.getByText('Use six digits and a letter.')).toBeInTheDocument()

    await user.clear(within(form).getByLabelText('Index number'))
    await user.type(within(form).getByLabelText('Index number'), '240000z')
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(await screen.findByText(/Nimali Rep can now sign in/)).toBeInTheDocument()
    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect(JSON.parse(String(post[1]!.body))).toMatchObject({
      roles: ['Student', 'StudentRep'], batchId: 'b-it-2024', indexNumber: '240000Z',
    })
  })

  it('edits an account without touching the email or password', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/admin/users')

    await user.click(await screen.findByRole('button', { name: 'Edit Sample Student' }))
    const form = screen.getByRole('region', { name: 'Edit Sample Student' })
    expect(within(form).getByLabelText('Email')).toBeDisabled()
    expect(within(form).queryByLabelText('Password')).not.toBeInTheDocument()
    expect(within(form).getByLabelText('Index number')).toHaveValue('244087I')
    await within(form).findByRole('option', { name: 'AI 2025 Batch' })
    await user.selectOptions(within(form).getByLabelText('Batch'), 'AI 2025 Batch')
    await user.click(within(form).getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText('Sample Student is updated.')).toBeInTheDocument()
    const put = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')!
    expect(put[0]).toBe('/api/v1/users/u2')
    expect(JSON.parse(String(put[1]!.body))).toEqual({
      fullName: 'Sample Student', roles: ['Student'], batchId: 'b-ai-2025', indexNumber: '244087I',
    })
  })

  it('shows a used index number next to its field', async () => {
    setup({
      onChange: () =>
        jsonResponse({ code: 'INDEX_NUMBER_USED', detail: 'Another account already has the index number 244087I.' }, 409),
    })
    const user = userEvent.setup()
    renderApp('/admin/users')

    await user.click(await screen.findByRole('button', { name: 'Edit Sample Student' }))
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    await waitFor(() => expect(screen.getByLabelText('Index number')).toHaveAttribute('aria-invalid', 'true'))
    expect(screen.getByLabelText('Email')).not.toHaveAttribute('aria-invalid')
  })

  it('deactivates after asking, and reactivates', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/admin/users')

    await user.click(await screen.findByRole('button', { name: 'Deactivate Sample Student' }))
    const dialog = screen.getByRole('dialog', { name: 'Deactivate account' })
    await user.click(within(dialog).getByRole('button', { name: 'Deactivate account' }))
    expect(await screen.findByText('Sample Student can no longer sign in.')).toBeInTheDocument()

    await user.click(await screen.findByRole('button', { name: 'Reactivate Sample Student' }))
    expect(await screen.findByText('Sample Student can sign in again.')).toBeInTheDocument()
  })

  it('explains why an account with history cannot be deleted', async () => {
    setup({
      onChange: (method) =>
        method === 'DELETE'
          ? jsonResponse({ code: 'IN_USE', detail: 'Deactivate the account instead.' }, 409)
          : undefined,
    })
    const user = userEvent.setup()
    renderApp('/admin/users')

    await user.click(await screen.findByRole('button', { name: 'Delete Sample Student' }))
    const dialog = screen.getByRole('dialog', { name: 'Delete account' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete account' }))

    expect(await within(dialog).findByText('Deactivate the account instead.')).toBeInTheDocument()
  })

  it('does not let you take away your own access', async () => {
    setup({ user: { ...testUser, id: 'u1' } })
    const user = userEvent.setup()
    renderApp('/admin/users')

    await user.click(await screen.findByRole('button', { name: 'Edit System Administrator' }))
    const form = screen.getByRole('region', { name: 'Edit System Administrator' })
    expect(within(form).getByRole('checkbox', { name: 'Administrator' })).toBeDisabled()
    expect(within(form).getByRole('checkbox', { name: 'Lecturer' })).toBeEnabled()
    expect(screen.queryByRole('button', { name: 'Deactivate System Administrator' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Delete System Administrator' })).not.toBeInTheDocument()
  })

  it('gives one person several staff roles and links the lecturer record', async () => {
    const fetchMock = setup({ user: { ...testUser, id: 'u1' } })
    const user = userEvent.setup()
    renderApp('/admin/users')

    await user.click(await screen.findByRole('button', { name: 'Edit System Administrator' }))
    const form = screen.getByRole('region', { name: 'Edit System Administrator' })
    await user.click(within(form).getByRole('checkbox', { name: 'Lecturer' }))
    await within(form).findByRole('option', { name: 'Dr. Nadeesha Perera' })
    // This record already belongs to another account.
    expect(within(form).queryByRole('option', { name: 'Mr. Tharindu Silva' })).not.toBeInTheDocument()
    await user.selectOptions(within(form).getByLabelText('Lecturer record'), 'Dr. Nadeesha Perera')
    await user.click(within(form).getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText('System Administrator is updated.')).toBeInTheDocument()
    const puts = fetchMock.mock.calls.filter(([, init]) => init?.method === 'PUT')
    expect(puts.map(([url]) => url)).toEqual(['/api/v1/users/u1', '/api/v1/users/u1/lecturer'])
    expect(JSON.parse(String(puts[0][1]!.body))).toMatchObject({ roles: ['Admin', 'Lecturer'] })
    expect(JSON.parse(String(puts[1][1]!.body))).toEqual({ lecturerId: 'l-1' })
  })

  it('does not mix student and staff roles', async () => {
    setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')
    await user.click(screen.getByRole('button', { name: 'Add student' }))
    const box = (name: string) => screen.getByRole('checkbox', { name })

    await user.click(box('Coordinator'))
    expect(box('Student')).not.toBeChecked()

    await user.click(box('Student representative'))
    expect(box('Coordinator')).not.toBeChecked()
    expect(box('Student')).toBeChecked()

    await user.click(box('Student'))
    expect(box('Student representative')).not.toBeChecked()
    await user.click(screen.getByRole('button', { name: 'Create account' }))
    expect(screen.getByText('Choose at least one role.')).toBeInTheDocument()
  })

  it('suggests a student email, warns about the year and refuses other domains', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    renderApp('/admin/users')
    await screen.findByRole('table')
    await user.click(screen.getByRole('button', { name: 'Add student' }))
    const email = screen.getByLabelText('Email')

    await user.type(screen.getByLabelText('Full name'), 'A.B. Example')
    await screen.findByRole('option', { name: 'IT 2024 Batch' })
    await user.selectOptions(screen.getByLabelText('Batch'), 'IT 2024 Batch')
    await user.click(screen.getByRole('button', { name: 'Use exampleab24@uom.lk' }))
    expect(email).toHaveValue('exampleab24@uom.lk')

    await user.clear(email)
    await user.type(email, 'exampleab23@uom.lk')
    expect(screen.getByText(/usually end with the batch year \(2024\)/)).toBeInTheDocument()

    await user.clear(email)
    await user.type(email, 'someone@gmail.com')
    await user.click(screen.getByRole('button', { name: 'Create account' }))
    expect(screen.getByText('Use the university email address, ending with @uom.lk.')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
  })

  it('is not open to students', () => {
    setup({ user: { ...testUser, roles: ['Student'] } })
    renderApp('/admin/users')

    expect(screen.queryByRole('heading', { name: 'Users & Access' })).not.toBeInTheDocument()
  })
})
