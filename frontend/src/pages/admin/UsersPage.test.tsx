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

const existing: UserListItem[] = [
  {
    id: 'u1', email: 'admin@uom.example', fullName: 'System Administrator',
    roles: ['Admin'], batchId: null, batchName: null,
  },
  {
    id: 'u2', email: 'student@uom.example', fullName: 'Sample Student',
    roles: ['Student'], batchId: 'b-it-2024', batchName: 'IT 2024 Batch',
  },
]

type CreateHandler = (body: Record<string, unknown>) => Response

function setup({
  user = testUser,
  onCreate,
}: { user?: User; onCreate?: CreateHandler } = {}) {
  storeSession({ ...makeSession(), user })
  const users = [...existing]

  const fetchMock = mockFetch((url, init) => {
    const { pathname, searchParams } = new URL(url, 'http://localhost')

    if (pathname === '/api/auth/me') return jsonResponse(user)
    if (pathname === '/api/v1/batches') return jsonResponse({ items: batches, total: batches.length })
    if (pathname === '/api/v1/users' && init?.method === 'POST') {
      const body = JSON.parse(String(init.body)) as Record<string, unknown>
      if (onCreate) return onCreate(body)
      const created: UserListItem = {
        id: 'new', email: String(body.email), fullName: String(body.fullName),
        roles: [String(body.role)], batchId: body.batchId as string | null,
        batchName: batches.find((b) => b.id === body.batchId)?.name ?? null,
      }
      users.push(created)
      return jsonResponse(created, 201)
    }
    if (pathname === '/api/v1/users') {
      const role = searchParams.get('role')
      const items = users.filter((u) => !role || u.roles.includes(role))
      return jsonResponse({ items, page: 1, pageSize: 100, total: items.length })
    }
    return jsonResponse({}, 404)
  })

  return fetchMock
}

async function fillStudentForm(user: ReturnType<typeof userEvent.setup>, password = 'Student123') {
  await user.click(screen.getByRole('button', { name: 'Add student' }))
  const form = screen.getByRole('region', { name: 'Add a student' })
  await user.type(within(form).getByLabelText('Full name'), 'Kamal Perera')
  await user.type(within(form).getByLabelText('Email'), 'kamal@uom.example')
  await within(form).findByRole('option', { name: 'AI 2025 Batch' })
  await user.selectOptions(within(form).getByLabelText('Batch'), 'AI 2025 Batch')
  await user.type(within(form).getByLabelText('Password'), password)
  await user.type(within(form).getByLabelText('Confirm password'), password)
  return form
}

describe('Users & Access', () => {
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
      await screen.findByText('Kamal Perera can now sign in with kamal@uom.example.'),
    ).toBeInTheDocument()
    expect(await screen.findByText('Kamal Perera')).toBeInTheDocument()
    expect(screen.getByText('AI 2025 Batch')).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Add a student' })).not.toBeInTheDocument()

    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect(JSON.parse(String(post[1]!.body))).toEqual({
      fullName: 'Kamal Perera',
      email: 'kamal@uom.example',
      role: 'Student',
      batchId: 'b-ai-2025',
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
          { code: 'DUPLICATE', detail: 'An account with the email kamal@uom.example already exists.' },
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
    await user.selectOptions(within(form).getByLabelText('Role'), 'Lecturer')

    expect(screen.getByRole('heading', { name: 'Add an account' })).toBeInTheDocument()
    expect(screen.queryByLabelText('Batch')).not.toBeInTheDocument()
  })

  it('is not open to students', () => {
    setup({ user: { ...testUser, roles: ['Student'] } })
    renderApp('/admin/users')

    expect(screen.queryByRole('heading', { name: 'Users & Access' })).not.toBeInTheDocument()
  })
})
