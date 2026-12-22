// The hall manager's dashboard and moving classes out of a closed hall
// (backend: RoleDashboardsController, MaintenanceController, ClassChangesController).
import { apiCall } from './apiClient'

export interface HallState {
  hallId: string
  name: string
  buildingId: string
  buildingName: string
  capacity: number
  hallType: 'LECTURE_HALL' | 'COMPUTER_LAB'
  equipment: string[]
  status: 'AVAILABLE' | 'MAINTENANCE'
  maintenanceUntil: string | null
}

export interface DisplacedSessions {
  maintenanceId: string
  hallId: string
  hallName: string
  startsAt: string
  endsAt: string
  reason: string
  classesAffected: number
}

/** The seats of a CA exam in one of the manager's halls, by index number. */
export interface HallExamRoom {
  hallId: string
  hallName: string
  firstIndex: string
  lastIndex: string
  studentCount: number
}

/** A scheduled CA exam in the manager's halls; only the manager's own rooms are listed. */
export interface HallExam {
  examId: string
  subjectCode: string
  subjectName: string
  batchName: string
  startsAt: string
  endsAt: string
  rooms: HallExamRoom[]
}

export interface HallDashboard {
  managedHalls: number
  availableHalls: number
  underMaintenance: number
  todaysBookings: number
  halls: HallState[]
  displacedSessions: DisplacedSessions[]
  upcomingExams: HallExam[]
}

export interface RelocationMove {
  class: {
    occurrenceId: string
    date: string
    startTime: string
    endTime: string
    subjectCode: string
    batchName: string
  }
  newHall: { hallName: string; capacity: number } | null
  note: string | null
}

export interface RelocationPlan {
  placedCount: number
  unplacedCount: number
  moves: RelocationMove[]
}

export interface RelocationOutcome {
  moved: number
  notPlaced: number
  failed: number
}

export function fetchHallDashboard(token: string) {
  return apiCall<HallDashboard>('/api/v1/dashboard/hall', token)
}

/** A proposal only: nothing changes until it is applied. */
export function fetchRelocationPlan(token: string, maintenanceId: string) {
  return apiCall<RelocationPlan>(`/api/v1/maintenance/${maintenanceId}/relocation-plan`, token)
}

export function applyRelocationPlan(token: string, maintenanceId: string) {
  return apiCall<RelocationOutcome>(`/api/v1/maintenance/${maintenanceId}/relocate-classes`, token, {
    method: 'POST',
    body: {},
  })
}
