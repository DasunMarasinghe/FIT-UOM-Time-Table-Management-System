// Users & Access (admin only). Backend: UsersController and BatchesController.

export interface UserListItem {
  id: string
  email: string
  fullName: string
  roles: string[]
  batchId: string | null
  batchName: string | null
  /** The lecturer record (Lecturers page) this account signs in as. */
  lecturerId: string | null
  lecturerName: string | null
  /** A student's university index number. */
  indexNumber: string | null
  /** False when an admin has deactivated the account. */
  isActive: boolean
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
  /** Several staff roles, or Student with or without StudentRep. Never both kinds. */
  roles: string[]
  batchId: string | null
  indexNumber: string | null
  /** For lecturers; set with linkLecturer when editing. */
  lecturerId?: string | null
}

/** The email and password cannot be changed here. */
export type UserChanges = Omit<NewUser, 'email' | 'password' | 'lecturerId'>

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
  filters: { role?: string; search?: string; page?: number; pageSize?: number; sort?: string } = {},
) {
  const query = new URLSearchParams({ pageSize: String(filters.pageSize ?? 100) })
  if (filters.page) query.set('page', String(filters.page))
  if (filters.sort) query.set('sort', filters.sort)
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

/** Reads a failed save into messages for the form. */
async function saveFailure(response: Response, fallback: string): Promise<UsersApiError> {
  const body = (await response.json().catch(() => ({}))) as {
    code?: string
    detail?: string
    errors?: Record<string, string[]>
  }

  if (response.status === 409) {
    const message = body.detail ?? 'This email is already used.'
    const field = body.code === 'INDEX_NUMBER_USED' ? 'indexNumber' : body.code === 'LECTURER_LINKED' ? 'lecturerId' : body.code === 'DUPLICATE' ? 'email' : null
    return new UsersApiError(409, message, field ? { [field]: [message] } : {})
  }

  if (response.status === 400) {
    return new UsersApiError(400, 'Please fix the highlighted fields.', toFieldErrors(body.errors))
  }

  return new UsersApiError(response.status, body.detail ?? fallback)
}

const json = (method: string, body: unknown): RequestInit => ({
  method,
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify(body),
})

export async function createUser(token: string, user: NewUser): Promise<UserListItem> {
  const response = await send('/api/v1/users', token, json('POST', user))
  if (response.ok) return (await response.json()) as UserListItem
  throw await saveFailure(response, 'Could not create the account. Please try again later.')
}

export async function updateUser(token: string, id: string, changes: UserChanges): Promise<UserListItem> {
  const response = await send(`/api/v1/users/${id}`, token, json('PUT', changes))
  if (response.ok) return (await response.json()) as UserListItem
  throw await saveFailure(response, 'Could not save the account. Please try again later.')
}

/** Stops the person signing in, or lets them in again. */
export async function setUserActive(token: string, id: string, active: boolean): Promise<UserListItem> {
  const response = await send(`/api/v1/users/${id}/active`, token, json('PUT', { active }))
  if (response.ok) return (await response.json()) as UserListItem
  throw await saveFailure(response, 'Could not change the account. Please try again later.')
}

/** Links the account to a lecturer record, so they see their own classes. Null unlinks it. */
export async function linkLecturer(token: string, id: string, lecturerId: string | null): Promise<UserListItem> {
  const response = await send(`/api/v1/users/${id}/lecturer`, token, json('PUT', { lecturerId }))
  if (response.ok) return (await response.json()) as UserListItem
  throw await saveFailure(response, 'Could not link the lecturer record. Please try again later.')
}

/** Refused (409) when requests or timetable changes carry the person's name. */
export async function deleteUser(token: string, id: string): Promise<void> {
  const response = await send(`/api/v1/users/${id}`, token, { method: 'DELETE' })
  if (!response.ok) throw await saveFailure(response, 'Could not delete the account. Please try again later.')
}
