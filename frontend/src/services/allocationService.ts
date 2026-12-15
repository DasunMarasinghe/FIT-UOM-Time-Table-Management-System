// API calls for screens 04 (lecturer allocation), 09 (session changes), 20 (my availability),
// 30 (my workload) and 38 (workload balance). The allocation, availability and workload
// endpoints are Member 4's; session changes are Member 5's. Errors come back as ApiError.
import { apiCall } from './apiClient'
import type { LecturerWorkload } from './reportsService'

export type { LecturerWorkload } from './reportsService'

interface Paged<T> {
  items: T[]
  total: number
}

/** Every page of a list endpoint (100 a page). */
export async function allPages<T>(token: string, path: string, params: Record<string, string> = {}) {
  const items: T[] = []
  for (let page = 1; ; page++) {
    const query = new URLSearchParams({ ...params, page: String(page), pageSize: '100' })
    const result = await apiCall<Paged<T>>(`${path}?${query}`, token)
    items.push(...result.items)
    if (items.length >= result.total || result.items.length === 0) return items
  }
}

// ---------- allocations (screen 04) ----------

export type AllocationRole = 'MAIN' | 'ASSISTANT'

export interface Allocation {
  id: string
  offeringId: string
  semesterId: string
  subjectCode: string
  subjectName: string
  batchName: string
  lecturerId: string
  lecturerName: string
  weeklyHours: number
  role: AllocationRole
}

export interface AllocationRequest {
  offeringId: string
  lecturerId: string
  weeklyHours: number
  role: AllocationRole
}

export function listAllocations(
  token: string,
  filter: { semesterId?: string; lecturerId?: string; offeringId?: string },
) {
  const params = Object.fromEntries(Object.entries(filter).filter(([, v]) => v)) as Record<string, string>
  return allPages<Allocation>(token, '/api/v1/allocations', params)
}

export function createAllocation(token: string, request: AllocationRequest) {
  return apiCall<Allocation>('/api/v1/allocations', token, { method: 'POST', body: request })
}

export function updateAllocation(token: string, id: string, request: AllocationRequest) {
  return apiCall<Allocation>(`/api/v1/allocations/${id}`, token, { method: 'PUT', body: request })
}

export function deleteAllocation(token: string, id: string) {
  return apiCall<void>(`/api/v1/allocations/${id}`, token, { method: 'DELETE' })
}

/** A lecturer who could teach an offering, best first (lecturers already on it are left out). */
export interface LecturerSuggestion {
  lecturerId: string
  lecturerName: string
  departmentCode: string
  score: number
  currentWeeklyHours: number
  maxWeeklyHours: number
  freeWeeklyHours: number
  overLimit: boolean
  reason: string
  warning: string | null
}

export function listLecturerSuggestions(token: string, offeringId: string) {
  return apiCall<LecturerSuggestion[]>(`/api/v1/offerings/${offeringId}/lecturer-suggestions`, token)
}

// ---------- workload (screens 04 and 38) ----------

export interface Department {
  id: string
  code: string
  name: string
}

export function listDepartments(token: string) {
  return allPages<Department>(token, '/api/v1/departments')
}

/** Lecturers' weekly hours in a semester, most loaded first (Coordinator and Admin). */
export function listWorkload(token: string, semesterId: string, departmentId?: string) {
  return allPages<LecturerWorkload>(token, '/api/v1/workload', {
    semesterId,
    ...(departmentId ? { departmentId } : {}),
  })
}

// ---------- availability (screens 20 and 38) ----------

export type Day = 'MONDAY' | 'TUESDAY' | 'WEDNESDAY' | 'THURSDAY' | 'FRIDAY' | 'SATURDAY' | 'SUNDAY'

/** A weekly window: "available" limits the day to these times; unavailable blocks them. */
export interface AvailabilityWindow {
  dayOfWeek: Day
  startTime: string
  endTime: string
  available: boolean
  reason: string | null
}

export interface LecturerAvailability {
  lecturerId: string
  lecturerName: string
  windows: AvailabilityWindow[]
}

export function getMyAvailability(token: string) {
  return apiCall<LecturerAvailability>('/api/v1/me/availability', token)
}

/** Saving replaces every earlier window. */
export function saveMyAvailability(token: string, windows: AvailabilityWindow[]) {
  return apiCall<LecturerAvailability>('/api/v1/me/availability', token, {
    method: 'PUT',
    body: { windows },
  })
}

export function getLecturerAvailability(token: string, lecturerId: string) {
  return apiCall<LecturerAvailability>(`/api/v1/lecturers/${lecturerId}/availability`, token)
}

// ---------- session changes (screen 09) ----------

export type ChangeType = 'CANCEL' | 'RESCHEDULE' | 'RELOCATE'

export interface SessionChange {
  id: string
  occurrenceId: string
  type: ChangeType
  subjectCode: string
  subjectName: string
  batchId: string
  batchName: string
  lecturerName: string
  previousDate: string
  previousStartTime: string
  previousEndTime: string
  previousHallName: string
  newDate: string | null
  newStartTime: string | null
  newEndTime: string | null
  newHallName: string | null
  reason: string
  changedBy: string
  changedAt: string
}

/** Changes to classes dated between from and to (both inclusive), newest first. */
export function listSessionChanges(
  token: string,
  filter: { from: string; to: string; batchId?: string },
) {
  return allPages<SessionChange>(token, '/api/v1/session-changes', {
    from: filter.from,
    to: filter.to,
    ...(filter.batchId ? { batchId: filter.batchId } : {}),
  })
}

/** One dated class. */
export interface ClassOccurrence {
  id: string
  sessionId: string
  date: string
  startTime: string
  endTime: string
  subjectCode: string
  sessionType: 'LECTURE' | 'LAB' | 'TUTORIAL'
  batchId: string
  batchName: string
  groupNumber: number | null
  lecturerName: string
  hallName: string
  isOnline: boolean
  status: 'SCHEDULED' | 'CANCELLED' | 'MOVED'
}

/** Classes between two dates (at most 62 days apart). */
export function listClasses(token: string, from: string, to: string, semesterId?: string) {
  const query = new URLSearchParams({ from, to, ...(semesterId ? { semesterId } : {}) })
  return apiCall<ClassOccurrence[]>(`/api/v1/occurrences?${query}`, token)
}

export function cancelClass(token: string, occurrenceId: string, reason: string) {
  return apiCall<{ change: SessionChange }>(`/api/v1/occurrences/${occurrenceId}/cancel`, token, {
    method: 'POST',
    body: { reason },
  })
}
