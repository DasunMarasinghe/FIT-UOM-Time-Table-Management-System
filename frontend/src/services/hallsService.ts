// API calls for the halls screens (15 Halls & Buildings, and later 36, 24 and 23).
// Backend: BuildingsController, HallsController, EquipmentController, MaintenanceController (Member 4).
import { allPages } from './allocationService'
import { apiCall } from './apiClient'

export type HallType = 'LECTURE_HALL' | 'COMPUTER_LAB'

export type EquipmentCondition = 'WORKING' | 'NEEDS_REPAIR' | 'OUT_OF_ORDER'

export interface Building {
  id: string
  name: string
  location: string | null
  hallCount: number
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

export interface Maintenance {
  id: string
  hallId: string
  hallName: string
  startsAt: string
  endsAt: string
  reason: string
}

export function listBuildings(token: string) {
  return allPages<Building>(token, '/api/v1/buildings')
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

/** Maintenance of a hall that has not ended yet, soonest first. */
export async function listUpcomingMaintenance(token: string, hallId: string) {
  const items = await allPages<Maintenance>(token, '/api/v1/maintenance', {
    hallId,
    from: new Date().toISOString(),
  })
  return items.sort((a, b) => a.startsAt.localeCompare(b.startsAt))
}
