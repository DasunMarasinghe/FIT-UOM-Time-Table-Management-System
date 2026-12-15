// Calls for the signed-in student's own data (backend: StudentController,
// NotificationsController). Every call needs the user's token.

export interface StudentProfile {
  fullName: string
  email: string
  batchId: string | null
  batchName: string | null
  programmeName: string | null
  intakeYear: number | null
}

export type SessionType = 'LECTURE' | 'LAB' | 'TUTORIAL'
export type ClassStatus = 'SCHEDULED' | 'CANCELLED' | 'MOVED'

/** One dated class. Date is a Sri Lanka date; times are Sri Lanka time ("08:15:00"). */
export interface StudentClass {
  id: string
  date: string
  startTime: string
  endTime: string
  subjectCode: string
  sessionType: SessionType
  batchName: string
  groupNumber: number | null
  lecturerName: string
  isOnline: boolean
  status: ClassStatus
}

export interface Notice {
  id: string
  type: string
  title: string
  body: string
  link: string | null
  createdAt: string
  readAt: string | null
}

interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  total: number
}

export class ApiError extends Error {
  readonly status: number

  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

async function getJson<T>(url: string, token: string): Promise<T> {
  let response: Response
  try {
    response = await fetch(url, { headers: { Authorization: `Bearer ${token}` } })
  } catch {
    throw new ApiError(0, 'Could not reach the server. Check your connection and try again.')
  }

  if (!response.ok) {
    throw new ApiError(
      response.status,
      response.status === 403
        ? 'You do not have access to this information.'
        : 'Could not load your information. Please try again later.',
    )
  }

  return (await response.json()) as T
}

export function fetchStudentProfile(token: string) {
  return getJson<StudentProfile>('/api/v1/student/profile', token)
}

/** Classes of the student's own batch, from and to are "YYYY-MM-DD" (inclusive). */
export function fetchStudentClasses(token: string, from: string, to: string) {
  const query = new URLSearchParams({ from, to })
  return getJson<StudentClass[]>(`/api/v1/student/occurrences?${query}`, token)
}

export async function fetchUnreadCount(token: string) {
  const { unread } = await getJson<{ unread: number }>(
    '/api/v1/notifications/unread-count',
    token,
  )
  return unread
}

export async function fetchNotices(token: string) {
  const { items } = await getJson<Paged<Notice>>(
    '/api/v1/notifications?pageSize=50',
    token,
  )
  return items
}

async function post(url: string, token: string) {
  const response = await fetch(url, { method: 'POST', headers: { Authorization: `Bearer ${token}` } }).catch(() => {
    throw new ApiError(0, 'Could not reach the server. Check your connection and try again.')
  })
  if (!response.ok) throw new ApiError(response.status, 'Could not mark it as read. Please try again.')
}

export function markNoticeRead(token: string, id: string) {
  return post(`/api/v1/notifications/${id}/read`, token)
}

export function markAllNoticesRead(token: string) {
  return post('/api/v1/notifications/read-all', token)
}
