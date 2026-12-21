// CA exams (backend: ExamsController, Member 2). The allocated lecturer or a coordinator finds a
// time, books the rooms and the batch is seated by index number. Dates and times are Sri Lanka time.
import { apiCall } from './apiClient'

export type VenueType = 'LECTURE_HALL' | 'COMPUTER_LAB'
export type ExamStatus = 'SCHEDULED' | 'CANCELLED'
export type ExamWeekday = 'MONDAY' | 'TUESDAY' | 'WEDNESDAY' | 'THURSDAY' | 'FRIDAY'

/** One room of an exam and the index range seated in it (null when nobody is seated there). */
export interface ExamRoom {
  hallId: string
  hallName: string
  buildingName: string
  capacity: number
  /** Seats for students: the capacity less the seat margin. */
  usableSeats: number
  firstIndex: string | null
  lastIndex: string | null
  studentCount: number
}

/** A time the exam could be held, with its rooms. The first option is the best fit. */
export interface ExamOption {
  date: string
  startTime: string
  endTime: string
  score: number
  reasons: string[]
  totalSeats: number
  oneBuilding: boolean
  rooms: ExamRoom[]
}

export interface ExamOptions {
  offeringId: string
  subjectCode: string
  batchName: string
  /** Student accounts in the batch. */
  students: number
  /** Students with no index number: they are not seated. */
  missingIndexNumbers: number
  options: ExamOption[]
}

export interface ExamOptionsRequest {
  offeringId: string
  durationMinutes: number
  venueType: VenueType
  /** First and last date to search, "YYYY-MM-DD" (at most 10 weeks). */
  from: string
  to: string
  days?: ExamWeekday[]
  seatMarginPercent?: number
}

export interface Exam {
  id: string
  offeringId: string
  semesterId: string
  subjectCode: string
  subjectName: string
  batchId: string
  batchName: string
  date: string
  startTime: string
  endTime: string
  startsAt: string
  endsAt: string
  durationMinutes: number
  venueType: VenueType
  seatMarginPercent: number
  status: ExamStatus
  cancelReason: string | null
  seatedStudents: number
  totalSeats: number
  missingIndexNumbers: number
  rooms: ExamRoom[]
  createdAt: string
}

export interface ExamBooked {
  exam: Exam
  /** Names of students with no index number, who were not seated. */
  unseatedStudents: string[]
}

export interface ExamSummary {
  id: string
  offeringId: string
  subjectCode: string
  subjectName: string
  batchName: string
  date: string
  startTime: string
  endTime: string
  durationMinutes: number
  venueType: VenueType
  roomCount: number
  seatedStudents: number
  status: ExamStatus
}

export interface BookExamRequest {
  offeringId: string
  durationMinutes: number
  venueType: VenueType
  date: string
  startTime: string
  hallIds: string[]
  seatMarginPercent?: number
}

interface Paged<T> {
  items: T[]
  total: number
}

export function findExamOptions(token: string, request: ExamOptionsRequest) {
  return apiCall<ExamOptions>('/api/v1/exams/options', token, { method: 'POST', body: request })
}

export function bookExam(token: string, request: BookExamRequest) {
  return apiCall<ExamBooked>('/api/v1/exams', token, { method: 'POST', body: request })
}

/** Every exam the signed-in person may see, newest first. */
export async function listExams(token: string, filter: { semesterId?: string; offeringId?: string } = {}) {
  const items: ExamSummary[] = []
  for (let page = 1; ; page++) {
    const query = new URLSearchParams({ page: String(page), pageSize: '100' })
    if (filter.semesterId) query.set('semesterId', filter.semesterId)
    if (filter.offeringId) query.set('offeringId', filter.offeringId)
    const result = await apiCall<Paged<ExamSummary>>(`/api/v1/exams?${query}`, token)
    items.push(...result.items)
    if (items.length >= result.total || result.items.length === 0) return items
  }
}

export function getExam(token: string, id: string) {
  return apiCall<Exam>(`/api/v1/exams/${id}`, token)
}

export function moveExam(token: string, id: string, move: { date: string; startTime: string; hallIds: string[] }) {
  return apiCall<ExamBooked>(`/api/v1/exams/${id}`, token, { method: 'PUT', body: move })
}

export function cancelExam(token: string, id: string, reason: string) {
  return apiCall<Exam>(`/api/v1/exams/${id}?${new URLSearchParams({ reason })}`, token, { method: 'DELETE' })
}
