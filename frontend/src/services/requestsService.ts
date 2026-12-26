// Class requests and their approval (backend: ClassRequestsController, Member 5).
// Coordinators and admins see every request; lecturers and student representatives see their own.
import { apiCall } from './apiClient'

export type RequestType = 'EXTRA' | 'MAKEUP' | 'REVISION'
export type RequestStatus = 'PENDING' | 'APPROVED' | 'REJECTED' | 'NEEDS_NEW_TIME' | 'CANCELLED'

export interface Approval {
  round: number
  step: number
  decision: 'APPROVED' | 'REJECTED'
  approverName: string
  comment: string | null
  decidedAt: string
}

export interface ClassRequest {
  id: string
  type: RequestType
  status: RequestStatus
  /** The requester's name. */
  requestedBy: string
  /** The requester's user id: compare it with the signed-in user. */
  requestedById: string
  offeringId: string
  subjectCode: string
  subjectName: string
  batchId: string
  batchName: string
  lecturerId: string
  lecturerName: string
  hallId: string
  hallName: string
  date: string
  startTime: string
  endTime: string
  isOnline: boolean
  groupNumber: number | null
  purpose: string
  participants: number | null
  replacesOccurrenceId: string | null
  requiredApprovals: number
  approvalsGiven: number
  decisionComment: string | null
  sessionId: string | null
  createdAt: string
  approvals: Approval[]
}

interface ClashItem {
  code: string
  message: string
}

/** The clash preview that comes with a submitted, approved or re-timed request. */
export interface RequestCheck {
  hasHardClashes: boolean
  hardClashes: ClashItem[]
  warnings: ClashItem[]
}

export interface RequestResult {
  request: ClassRequest
  check: RequestCheck | null
}

export interface NewRequest {
  type: RequestType
  offeringId: string
  hallId: string
  date: string
  startTime: string
  endTime: string
  purpose: string
  participants?: number
  replacesOccurrenceId?: string
  isOnline?: boolean
}

interface Paged<T> {
  items: T[]
  total: number
}

/** Every request the signed-in person may see, newest first. */
/** mine: only the person's own requests; coordinators and admins otherwise get everyone's. */
export async function listClassRequests(token: string, status?: RequestStatus, mine = false) {
  const items: ClassRequest[] = []
  for (let page = 1; ; page++) {
    const query = new URLSearchParams({ page: String(page), pageSize: '100', ...(status ? { status } : {}), ...(mine ? { mine: 'true' } : {}) })
    const result = await apiCall<Paged<ClassRequest>>(`/api/v1/class-requests?${query}`, token)
    items.push(...result.items)
    if (items.length >= result.total || result.items.length === 0) return items
  }
}

export function getClassRequest(token: string, id: string) {
  return apiCall<ClassRequest>(`/api/v1/class-requests/${id}`, token)
}

export function submitClassRequest(token: string, request: NewRequest) {
  return apiCall<RequestResult>('/api/v1/class-requests', token, { method: 'POST', body: request })
}

export function approveClassRequest(token: string, id: string, comment?: string) {
  return apiCall<RequestResult>(`/api/v1/class-requests/${id}/approve`, token, {
    method: 'POST',
    body: { comment: comment || null },
  })
}

export function rejectClassRequest(token: string, id: string, reason: string) {
  return apiCall<ClassRequest>(`/api/v1/class-requests/${id}/reject`, token, {
    method: 'POST',
    body: { reason },
  })
}

export function cancelClassRequest(token: string, id: string) {
  return apiCall<ClassRequest>(`/api/v1/class-requests/${id}/cancel`, token, { method: 'POST' })
}

/** After NEEDS_NEW_TIME: the requester picks another time or hall, and it goes back to PENDING. */
export function changeRequestTime(
  token: string,
  id: string,
  change: { hallId: string; date: string; startTime: string; endTime: string },
) {
  return apiCall<RequestResult>(`/api/v1/class-requests/${id}/time`, token, { method: 'PUT', body: change })
}
