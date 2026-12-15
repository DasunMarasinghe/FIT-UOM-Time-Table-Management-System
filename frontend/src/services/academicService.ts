// Academic data (Member 2): departments, subjects, batches, degree programmes, lecturers,
// semesters and calendar events. Backend: Controllers/Academic/AcademicControllers.cs.
// Errors come back as ApiError (see apiClient.ts): code "DUPLICATE" or "IN_USE" on 409,
// and per-field messages on 400.

import { apiCall } from './apiClient'

interface Paged<T> {
  items: T[]
  total: number
}

/** Every page of a list (the API returns at most 100 a page). */
async function all<T>(token: string, path: string, params: Record<string, string> = {}) {
  const items: T[] = []
  for (let page = 1; ; page++) {
    const query = new URLSearchParams({ ...params, page: String(page), pageSize: '100' })
    const result = await apiCall<Paged<T>>(`${path}?${query}`, token)
    items.push(...result.items)
    if (items.length >= result.total || result.items.length === 0) return items
  }
}

const byCode = <T extends { code: string }>(items: T[]) =>
  [...items].sort((a, b) => a.code.localeCompare(b.code))

// ---------- Departments ----------

export interface Department {
  id: string
  code: string
  name: string
}

export async function listDepartments(token: string) {
  return byCode(await all<Department>(token, '/api/v1/departments'))
}

// ---------- Subjects ----------

export interface Subject {
  id: string
  code: string
  name: string
  departmentId: string
  departmentCode: string
  credits: number
  weeklyHours: number
}

export interface SubjectRequest {
  code: string
  name: string
  departmentId: string
  credits: number
  weeklyHours: number
}

export async function listSubjects(
  token: string,
  filters: { search?: string; departmentId?: string } = {},
) {
  const params: Record<string, string> = {}
  if (filters.search?.trim()) params.search = filters.search.trim()
  if (filters.departmentId) params.departmentId = filters.departmentId
  return byCode(await all<Subject>(token, '/api/v1/subjects', params))
}

export const createSubject = (token: string, request: SubjectRequest) =>
  apiCall<Subject>('/api/v1/subjects', token, { method: 'POST', body: request })

export const updateSubject = (token: string, id: string, request: SubjectRequest) =>
  apiCall<Subject>(`/api/v1/subjects/${id}`, token, { method: 'PUT', body: request })

export const deleteSubject = (token: string, id: string) =>
  apiCall<void>(`/api/v1/subjects/${id}`, token, { method: 'DELETE' })

// ---------- Degree programmes ----------

export type ProgrammeStatus = 'ACTIVE' | 'INACTIVE'

export interface Programme {
  id: string
  code: string
  name: string
  departmentId: string
  departmentCode: string
  status: ProgrammeStatus
}

export interface ProgrammeRequest {
  code: string
  name: string
  departmentId: string
  status: ProgrammeStatus
}

export async function listProgrammes(
  token: string,
  filters: { search?: string; departmentId?: string; status?: ProgrammeStatus | '' } = {},
) {
  const params: Record<string, string> = {}
  if (filters.search?.trim()) params.search = filters.search.trim()
  if (filters.departmentId) params.departmentId = filters.departmentId
  if (filters.status) params.status = filters.status
  return byCode(await all<Programme>(token, '/api/v1/programmes', params))
}

export const createProgramme = (token: string, request: ProgrammeRequest) =>
  apiCall<Programme>('/api/v1/programmes', token, { method: 'POST', body: request })

export const updateProgramme = (token: string, id: string, request: ProgrammeRequest) =>
  apiCall<Programme>(`/api/v1/programmes/${id}`, token, { method: 'PUT', body: request })

export const deleteProgramme = (token: string, id: string) =>
  apiCall<void>(`/api/v1/programmes/${id}`, token, { method: 'DELETE' })

// ---------- Batches ----------

export interface Batch {
  id: string
  name: string
  degreeProgrammeId: string
  degreeProgrammeCode: string
  intakeYear: number
  size: number
}

export interface BatchRequest {
  name: string
  degreeProgrammeId: string
  intakeYear: number
  size: number
}

/** Newest intake first, then by name. */
export async function listBatches(
  token: string,
  filters: { search?: string; degreeProgrammeId?: string } = {},
) {
  const params: Record<string, string> = {}
  if (filters.search?.trim()) params.search = filters.search.trim()
  if (filters.degreeProgrammeId) params.degreeProgrammeId = filters.degreeProgrammeId
  const batches = await all<Batch>(token, '/api/v1/batches', params)
  return batches.sort((a, b) => b.intakeYear - a.intakeYear || a.name.localeCompare(b.name))
}

export const createBatch = (token: string, request: BatchRequest) =>
  apiCall<Batch>('/api/v1/batches', token, { method: 'POST', body: request })

export const updateBatch = (token: string, id: string, request: BatchRequest) =>
  apiCall<Batch>(`/api/v1/batches/${id}`, token, { method: 'PUT', body: request })

export const deleteBatch = (token: string, id: string) =>
  apiCall<void>(`/api/v1/batches/${id}`, token, { method: 'DELETE' })

/**
 * The batch's year of study in a semester: the semester's first calendar year minus the
 * intake year (2026/2027 makes the 2024 intake "Year 2"), at least 1.
 */
export function yearOfStudy(intakeYear: number, academicYear: string) {
  const start = Number(academicYear.slice(0, 4))
  return Number.isFinite(start) ? Math.max(1, start - intakeYear) : null
}

// ---------- Lecturers ----------

export interface Lecturer {
  id: string
  fullName: string
  email: string | null
  /** The sign-in account linked to this lecturer, if any. */
  userId: string | null
  departmentId: string
  departmentCode: string
  title: string
  maxWeeklyHours: number
}

export interface LecturerRequest {
  fullName: string
  email: string | null
  userId: string | null
  departmentId: string
  title: string
  maxWeeklyHours: number
}

/** Sorted by name. Search matches the name or email. */
export async function listLecturers(
  token: string,
  filters: { search?: string; departmentId?: string } = {},
) {
  const params: Record<string, string> = {}
  if (filters.search?.trim()) params.search = filters.search.trim()
  if (filters.departmentId) params.departmentId = filters.departmentId
  const lecturers = await all<Lecturer>(token, '/api/v1/lecturers', params)
  return lecturers.sort((a, b) => a.fullName.localeCompare(b.fullName))
}

export const createLecturer = (token: string, request: LecturerRequest) =>
  apiCall<Lecturer>('/api/v1/lecturers', token, { method: 'POST', body: request })

export const updateLecturer = (token: string, id: string, request: LecturerRequest) =>
  apiCall<Lecturer>(`/api/v1/lecturers/${id}`, token, { method: 'PUT', body: request })

export const deleteLecturer = (token: string, id: string) =>
  apiCall<void>(`/api/v1/lecturers/${id}`, token, { method: 'DELETE' })

/** "Dr. Nimal Perera" */
export const lecturerDisplayName = (l: Pick<Lecturer, 'title' | 'fullName'>) =>
  `${l.title} ${l.fullName}`.trim()

// ---------- Semesters ----------

export type SemesterStatus = 'DRAFT' | 'ACTIVE' | 'CLOSED'
export type WeekPattern = 'WEEKLY' | 'ODD_EVEN'

export interface Semester {
  id: string
  academicYear: string
  number: number
  /** ISO dates, e.g. "2026-10-19". */
  startDate: string
  endDate: string
  weekPattern: WeekPattern
  status: SemesterStatus
}

export interface SemesterRequest {
  academicYear: string
  number: number
  startDate: string
  endDate: string
  weekPattern: WeekPattern
  status: SemesterStatus
}

/** Newest first. */
export async function listAcademicSemesters(token: string) {
  const semesters = await all<Semester>(token, '/api/v1/semesters')
  return semesters.sort((a, b) => b.startDate.localeCompare(a.startDate))
}

export const createSemester = (token: string, request: SemesterRequest) =>
  apiCall<Semester>('/api/v1/semesters', token, { method: 'POST', body: request })

/**
 * Status only moves forward (DRAFT -> ACTIVE -> CLOSED). The API refuses with a 409 when
 * another semester is active, the semester is closed, its dates change while it has classes,
 * or it has unresolved clashes on activation; the message explains which.
 */
export const updateSemester = (token: string, id: string, request: SemesterRequest) =>
  apiCall<Semester>(`/api/v1/semesters/${id}`, token, { method: 'PUT', body: request })

export const deleteSemester = (token: string, id: string) =>
  apiCall<void>(`/api/v1/semesters/${id}`, token, { method: 'DELETE' })

export interface TeachingWeek {
  number: number
  startsOn: string
  endsOn: string
  parity: 'ODD' | 'EVEN'
  teachingDays: string[]
}

/** Numbered teaching weeks, leaving out exam and study weeks. */
export const listTeachingWeeks = (token: string, semesterId: string) =>
  apiCall<TeachingWeek[]>(`/api/v1/semesters/${semesterId}/teaching-weeks`, token)

export const semesterName = (s: Pick<Semester, 'academicYear' | 'number'>) =>
  `${s.academicYear} · Semester ${s.number}`

// ---------- Calendar events (non-teaching dates) ----------

export type CalendarEventType = 'HOLIDAY' | 'EXAM_WEEK' | 'STUDY_WEEK'

export interface CalendarEvent {
  id: string
  semesterId: string
  startsOn: string
  endsOn: string
  type: CalendarEventType
  name: string
}

export interface CalendarEventRequest {
  semesterId: string
  startsOn: string
  endsOn: string
  type: CalendarEventType
  name: string
}

/** Earliest first. */
export async function listCalendarEvents(token: string, semesterId: string) {
  const events = await all<CalendarEvent>(token, '/api/v1/calendar-events', { semesterId })
  return events.sort((a, b) => a.startsOn.localeCompare(b.startsOn))
}

export const createCalendarEvent = (token: string, request: CalendarEventRequest) =>
  apiCall<CalendarEvent>('/api/v1/calendar-events', token, { method: 'POST', body: request })

export const updateCalendarEvent = (token: string, id: string, request: CalendarEventRequest) =>
  apiCall<CalendarEvent>(`/api/v1/calendar-events/${id}`, token, { method: 'PUT', body: request })

export const deleteCalendarEvent = (token: string, id: string) =>
  apiCall<void>(`/api/v1/calendar-events/${id}`, token, { method: 'DELETE' })

/** "2026-10-19" -> "19 Oct 2026" */
export function formatDate(iso: string) {
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(y, m - 1, d).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })
}

// ---------- Semester rollover (screen 10) ----------

/** How many records a list has, without loading them (one item per page). */
async function count(token: string, path: string, params: Record<string, string> = {}) {
  const query = new URLSearchParams({ ...params, page: '1', pageSize: '1' })
  const result = await apiCall<Paged<unknown>>(`${path}?${query}`, token)
  return result.total
}

export interface RolloverPreview {
  offerings: number
  allocations: number
  sessions: number
  halls: number
  /** Offerings already in the target: the rollover needs an empty target. */
  targetOfferings: number
}

/** What a rollover from source to target would copy. The API has no dry run, so this counts. */
export async function previewRollover(token: string, sourceId: string, targetId: string): Promise<RolloverPreview> {
  const [offerings, allocations, sessions, halls, targetOfferings] = await Promise.all([
    count(token, '/api/v1/offerings', { semesterId: sourceId }),
    count(token, '/api/v1/allocations', { semesterId: sourceId }),
    count(token, '/api/v1/sessions', { semesterId: sourceId }),
    count(token, '/api/v1/halls'),
    count(token, '/api/v1/offerings', { semesterId: targetId }),
  ])
  return { offerings, allocations, sessions, halls, targetOfferings }
}

export interface RolloverSkip {
  kind: string
  item: string
  reason: string
}

export interface RolloverClash {
  sessionId: string
  item: string
  problems: string[]
}

export interface RolloverReport {
  sourceSemesterId: string
  targetSemesterId: string
  /** Years each batch moves on, e.g. 1 for 2026/2027 -> 2027/2028. */
  yearShift: number
  offeringsCopied: number
  allocationsCopied: number
  sessionsCopied: number
  classesCreated: number
  skipped: RolloverSkip[]
  /** Copied sessions saved without classes because they clash; fix them in Clash Resolution. */
  clashes: RolloverClash[]
}

/**
 * Copies the source semester's offerings, allocations and weekly sessions into an empty DRAFT
 * target. 409 TARGET_NOT_DRAFT / TARGET_NOT_EMPTY / INVALID_ROLLOVER explain a refusal.
 */
export const runRollover = (token: string, sourceId: string, targetId: string) =>
  apiCall<RolloverReport>(`/api/v1/semesters/${sourceId}/rollover`, token, {
    method: 'POST',
    body: { targetSemesterId: targetId },
  })
