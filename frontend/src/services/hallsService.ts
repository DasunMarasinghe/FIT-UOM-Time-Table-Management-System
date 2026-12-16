// API calls for the halls screens: 15 Halls & Buildings, 36 Hall Details and 24 Hall Maintenance.
// Backend: BuildingsController, HallsController, EquipmentController, MaintenanceController (Member 4).
import { allPages } from './allocationService'
import type { Day } from './allocationService'
import { apiCall } from './apiClient'

export type HallType = 'LECTURE_HALL' | 'COMPUTER_LAB'

export type EquipmentCondition = 'WORKING' | 'NEEDS_REPAIR' | 'OUT_OF_ORDER'

export interface Building {
  id: string
  name: string
  location: string | null
  /** The hall manager who looks after the building (an account id), if any. */
  managerId: string | null
  managerName: string | null
  hallCount: number
}

export interface BuildingRequest {
  name: string
  location: string | null
  managerId: string | null
}

export interface Hall {
  id: string
  name: string
  buildingId: string
  buildingName: string
  capacity: number
  hallType: HallType
}

export interface HallRequest {
  name: string
  buildingId: string
  capacity: number
  hallType: HallType
}

/** A kind of equipment, e.g. "Projector". */
export interface EquipmentType {
  id: string
  name: string
}

/** One kind of equipment in one hall. */
export interface HallEquipment {
  id: string
  hallId: string
  equipmentId: string
  equipmentName: string
  quantity: number
  condition: EquipmentCondition
}

/** A weekly window when a hall is open (or closed), in Sri Lanka time. No dates means always. */
export interface HallAvailability {
  id: string
  hallId: string
  dayOfWeek: Day
  startTime: string
  endTime: string
  available: boolean
  effectiveFrom: string | null
  effectiveTo: string | null
}

export interface HallAvailabilityRequest {
  dayOfWeek: Day
  startTime: string
  endTime: string
  available: boolean
  effectiveFrom: string | null
  effectiveTo: string | null
}

export interface HallEquipmentRequest {
  equipmentId: string
  quantity: number
  condition: EquipmentCondition
}

/** A class in a hall that is closing. */
export interface AffectedClass {
  occurrenceId: string
  date: string
  startTime: string
  endTime: string
  subjectCode: string
  batchName: string
  groupNumber: number | null
  lecturerName: string
  sessionType: 'LECTURE' | 'LAB' | 'TUTORIAL'
  isOnline: boolean
}

export interface Maintenance {
  id: string
  hallId: string
  hallName: string
  startsAt: string
  endsAt: string
  reason: string
  recordedByName?: string | null
  /** Only when one record is asked for: upcoming classes in the hall during the closure. */
  affectedClasses?: AffectedClass[]
}

export interface MaintenanceRequest {
  hallId: string
  startsAt: string
  endsAt: string
  reason: string
}

export function listBuildings(token: string) {
  return allPages<Building>(token, '/api/v1/buildings')
}

export function createBuilding(token: string, request: BuildingRequest) {
  return apiCall<Building>('/api/v1/buildings', token, { method: 'POST', body: request })
}

export function updateBuilding(token: string, id: string, request: BuildingRequest) {
  return apiCall<Building>(`/api/v1/buildings/${id}`, token, { method: 'PUT', body: request })
}

export function listEquipmentTypes(token: string) {
  return allPages<EquipmentType>(token, '/api/v1/equipment')
}

export function createHall(token: string, request: HallRequest) {
  return apiCall<Hall>('/api/v1/halls', token, { method: 'POST', body: request })
}

export function updateHall(token: string, id: string, request: HallRequest) {
  return apiCall<Hall>(`/api/v1/halls/${id}`, token, { method: 'PUT', body: request })
}

export function listHallEquipment(token: string, hallId: string) {
  return apiCall<HallEquipment[]>(`/api/v1/halls/${hallId}/equipment`, token)
}

/** Adds one working item of the equipment; quantity and condition are changed on Hall Details. */
export function addHallEquipment(token: string, hallId: string, equipmentId: string) {
  return apiCall<HallEquipment>(`/api/v1/halls/${hallId}/equipment`, token, {
    method: 'POST',
    body: { equipmentId, quantity: 1, condition: 'WORKING' },
  })
}

export function removeHallEquipment(token: string, hallId: string, id: string) {
  return apiCall<void>(`/api/v1/halls/${hallId}/equipment/${id}`, token, { method: 'DELETE' })
}

/** A hall that is free for a class, from best fit to worst. */
export interface HallSuggestion {
  hallId: string
  hallName: string
  buildingId: string
  buildingName: string
  hallType: HallType
  capacity: number
  spareSeats: number
  sameBuildingAsPreviousClass: boolean
  bookingsThatDay: number
}

/**
 * Halls free at a class's own time, smallest suitable hall first. Pass the class being moved
 * as `excludeOccurrenceId`, so it does not block its own hall. Times are Sri Lanka time.
 */
export function suggestHalls(
  token: string,
  query: {
    date: string
    startTime: string
    endTime: string
    batchId: string
    sessionType: 'LECTURE' | 'LAB' | 'TUTORIAL'
    excludeOccurrenceId: string
  },
) {
  const params = new URLSearchParams({
    date: query.date,
    start: query.startTime.slice(0, 5),
    end: query.endTime.slice(0, 5),
    batchId: query.batchId,
    sessionType: query.sessionType,
    excludeOccurrenceId: query.excludeOccurrenceId,
  })
  return apiCall<HallSuggestion[]>(`/api/v1/halls/suggestions?${params}`, token)
}

export function getHall(token: string, id: string) {
  return apiCall<Hall>(`/api/v1/halls/${id}`, token)
}

/** Adds or changes a hall's equipment with a quantity and condition. */
export function addHallEquipmentRecord(token: string, hallId: string, request: HallEquipmentRequest) {
  return apiCall<HallEquipment>(`/api/v1/halls/${hallId}/equipment`, token, { method: 'POST', body: request })
}

export function updateHallEquipment(token: string, hallId: string, id: string, request: HallEquipmentRequest) {
  return apiCall<HallEquipment>(`/api/v1/halls/${hallId}/equipment/${id}`, token, {
    method: 'PUT',
    body: request,
  })
}

export function listHallAvailability(token: string, hallId: string) {
  return apiCall<HallAvailability[]>(`/api/v1/halls/${hallId}/availability`, token)
}

export function addHallAvailability(token: string, hallId: string, request: HallAvailabilityRequest) {
  return apiCall<HallAvailability>(`/api/v1/halls/${hallId}/availability`, token, {
    method: 'POST',
    body: request,
  })
}

export function updateHallAvailability(
  token: string,
  hallId: string,
  id: string,
  request: HallAvailabilityRequest,
) {
  return apiCall<HallAvailability>(`/api/v1/halls/${hallId}/availability/${id}`, token, {
    method: 'PUT',
    body: request,
  })
}

export function removeHallAvailability(token: string, hallId: string, id: string) {
  return apiCall<void>(`/api/v1/halls/${hallId}/availability/${id}`, token, { method: 'DELETE' })
}

/** Maintenance that ends after `from` (an ISO time), soonest first; all halls unless one is given. */
export async function listMaintenance(token: string, filter: { hallId?: string; from?: string } = {}) {
  const params = Object.fromEntries(Object.entries(filter).filter(([, v]) => v)) as Record<string, string>
  const items = await allPages<Maintenance>(token, '/api/v1/maintenance', params)
  return items.sort((a, b) => a.startsAt.localeCompare(b.startsAt))
}

/** Maintenance of a hall that has not ended yet. */
export function listUpcomingMaintenance(token: string, hallId: string) {
  return listMaintenance(token, { hallId, from: new Date().toISOString() })
}

/** One record, with the upcoming classes it affects. */
export function getMaintenance(token: string, id: string) {
  return apiCall<Maintenance>(`/api/v1/maintenance/${id}`, token)
}

/** Records a closure. The answer lists the upcoming classes it affects. */
export function createMaintenance(token: string, request: MaintenanceRequest) {
  return apiCall<Maintenance>('/api/v1/maintenance', token, { method: 'POST', body: request })
}

export function deleteMaintenance(token: string, id: string) {
  return apiCall<void>(`/api/v1/maintenance/${id}`, token, { method: 'DELETE' })
}
