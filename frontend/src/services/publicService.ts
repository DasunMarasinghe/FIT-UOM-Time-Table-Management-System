// The public timetable display (backend: PublicTimetableController). No sign-in needed.
import { apiCall } from './apiClient'

export interface PublicClass {
  startTime: string
  endTime: string
  subjectCode: string
  subjectName: string
  sessionType: 'LECTURE' | 'LAB' | 'TUTORIAL'
  batchName: string
  groupNumber: number | null
  hallName: string
  isOnline: boolean
  status: 'SCHEDULED' | 'CANCELLED' | 'MOVED'
}

export interface PublicTimetable {
  date: string
  updatedAt: string
  classes: PublicClass[]
}

/** One day's published classes; without a date the API uses today. */
export function fetchPublicTimetable(date?: string) {
  const query = date ? `?date=${date}` : ''
  return apiCall<PublicTimetable>(`/api/v1/public/timetable${query}`, null)
}
