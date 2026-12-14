// Reports for coordinators and admins (backend: ReportsController, screens 07 and 39).
// Each report is JSON for the screen, or a CSV file for "Export spreadsheet".

import { apiCall, downloadFile } from './apiClient'

export type Weekday =
  | 'MONDAY'
  | 'TUESDAY'
  | 'WEDNESDAY'
  | 'THURSDAY'
  | 'FRIDAY'
  | 'SATURDAY'
  | 'SUNDAY'

export interface ReportPeriod {
  semesterId: string
  semesterName: string
  from: string
  to: string
}

export interface HallUsage {
  hallId: string
  hallName: string
  buildingName: string
  openHours: number
  bookedHours: number
  usedPercent: number | null
  weeks: { weekStart: string; openHours: number; bookedHours: number; usedPercent: number | null }[]
  /** The weekday with the most booked hours; null when nothing is booked. */
  peakDay: Weekday | null
}

/** One cell of the peak-hour grid. Times are "HH:MM:SS". */
export interface PeakHour {
  day: Weekday
  from: string
  to: string
  usedPercent: number | null
}

export interface UtilisationReport {
  period: ReportPeriod
  openHours: number
  bookedHours: number
  usedPercent: number | null
  halls: HallUsage[]
  peakHours: PeakHour[]
}

export interface ChangeCounts {
  cancellations: number
  reschedules: number
  relocations: number
}

export interface ChangeRow {
  date: string
  startTime: string
  endTime: string
  hallName: string
  subjectCode: string
  batchName: string
  lecturerName: string
  type: 'CANCEL' | 'RESCHEDULE' | 'RELOCATE'
  reason: string
  newDate: string | null
  newStartTime: string | null
  newEndTime: string | null
  newHallName: string | null
  changedBy: string
  changedAt: string
}

export interface ChangeReport {
  period: ReportPeriod
  totals: ChangeCounts
  bySubject: { subjectCode: string; subjectName: string; counts: ChangeCounts }[]
  byLecturer: { lecturerId: string; lecturerName: string; counts: ChangeCounts }[]
  byWeek: { weekStart: string; counts: ChangeCounts }[]
  changes: ChangeRow[]
}

export interface LecturerWorkload {
  lecturerId: string
  lecturerName: string
  departmentCode: string
  maxWeeklyHours: number
  plannedWeeklyHours: number
  averageWeekHours: number
  busiestWeekHours: number
  busiestWeek: string | null
  loadPercent: number
  status: 'OK' | 'NEAR' | 'OVER'
  canTakeMore: boolean
}

export interface WorkloadReport {
  period: ReportPeriod
  lecturers: LecturerWorkload[]
}

export type ReportName = 'utilisation' | 'changes' | 'workload'

export interface ReportFilter {
  semesterId?: string
  from?: string
  to?: string
}

export type ReportFormat = 'csv' | 'pdf'

function query(filter: ReportFilter, format?: ReportFormat) {
  const params = new URLSearchParams()
  if (filter.semesterId) params.set('semesterId', filter.semesterId)
  if (filter.from) params.set('from', filter.from)
  if (filter.to) params.set('to', filter.to)
  if (format) params.set('format', format)
  const text = params.toString()
  return text ? `?${text}` : ''
}

export function fetchUtilisation(token: string, filter: ReportFilter = {}) {
  return apiCall<UtilisationReport>(`/api/v1/reports/utilisation${query(filter)}`, token)
}

export function fetchChanges(token: string, filter: ReportFilter = {}) {
  return apiCall<ChangeReport>(`/api/v1/reports/changes${query(filter)}`, token)
}

/** Workload is for the whole semester, so only the semester is used. */
export function fetchWorkload(token: string, semesterId?: string) {
  return apiCall<WorkloadReport>(`/api/v1/reports/workload${query({ semesterId })}`, token)
}

/** How many teaching allocations (lecturer + subject offering) the semester has. */
export async function fetchAllocationCount(token: string, semesterId: string) {
  const query = new URLSearchParams({ semesterId, page: '1', pageSize: '1' })
  const { total } = await apiCall<{ total: number }>(`/api/v1/allocations?${query}`, token)
  return total
}

const fileNames: Record<ReportName, string> = {
  utilisation: 'hall-utilisation',
  changes: 'timetable-changes',
  workload: 'lecturer-workload',
}

/** "Export spreadsheet" (CSV) or "Export PDF": the report as a file. */
export function exportReport(
  token: string,
  report: ReportName,
  filter: ReportFilter = {},
  format: ReportFormat = 'csv',
) {
  const f = report === 'workload' ? { semesterId: filter.semesterId } : filter
  return downloadFile(`/api/v1/reports/${report}${query(f, format)}`, token, `${fileNames[report]}.${format}`)
}
