// Users & Access (admin only). Backend: UsersController and BatchesController.

export interface UserListItem {
  id: string
  email: string
  fullName: string
  roles: string[]
  batchId: string | null
  batchName: string | null
}

export interface Batch {
  id: string
  name: string
  degreeProgrammeCode: string
  intakeYear: number
}

export interface NewUser {
  email: string
  fullName: string
  password: string
  role: string
  batchId: string | null
}

interface Paged<T> {
  items: T[]
  total: number
}

/** A failed request. fieldErrors maps a form field ("email", "password", ...) to messages. */
export class UsersApiError extends Error {
  readonly status: number
  readonly fieldErrors: Record<string, string[]>

  constructor(status: number, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message)
    this.name = 'UsersApiError'
    this.status = status
    this.fieldErrors = fieldErrors
  }
}

async function send(url: string, token: string, init: RequestInit = {}) {
  try {
    return await fetch(url, {
      ...init,
      headers: { ...init.headers, Authorization: `Bearer ${token}` },
    })
  } catch {
    throw new UsersApiError(0, 'Could not reach the server. Check your connection and try again.')
  }
}

async function getJson<T>(url: string, token: string): Promise<T> {
  const response = await send(url, token)
  if (!response.ok) {
    throw new UsersApiError(response.status, 'Could not load the list. Please try again later.')
  }
  return (await response.json()) as T
}

export async function listUsers(
  token: string,
  filters: { role?: string; search?: string } = {},
) {
  const query = new URLSearchParams({ pageSize: '100' })
  if (filters.role) query.set('role', filters.role)
  if (filters.search?.trim()) query.set('search', filters.search.trim())

  return getJson<Paged<UserListItem>>(`/api/v1/users?${query}`, token)
}

export async function listBatches(token: string) {
  const { items } = await getJson<Paged<Batch>>('/api/v1/batches?pageSize=100', token)
  return [...items].sort((a, b) => a.name.localeCompare(b.name))
}

/** Server field names are "Email", "BatchId", "password"...; the form uses camelCase. */
function toFieldErrors(errors: Record<string, string[]> | undefined) {
  const result: Record<string, string[]> = {}
  for (const [key, messages] of Object.entries(errors ?? {})) {
    result[key.charAt(0).toLowerCase() + key.slice(1)] = messages
  }
  return result
}

export async function createUser(token: string, user: NewUser): Promise<UserListItem> {
  const response = await send('/api/v1/users', token, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(user),
  })

  if (response.ok) return (await response.json()) as UserListItem

  const body = (await response.json().catch(() => ({}))) as {
    detail?: string
    errors?: Record<string, string[]>
  }

  if (response.status === 409) {
    throw new UsersApiError(409, body.detail ?? 'This email is already used.', {
      email: [body.detail ?? 'This email is already used.'],
    })
  }

  if (response.status === 400) {
    throw new UsersApiError(400, 'Please fix the highlighted fields.', toFieldErrors(body.errors))
  }

  throw new UsersApiError(response.status, 'Could not create the account. Please try again later.')
}
