// Small text helpers for the halls screens. Dates and times are shown in Sri Lanka time.
import type { Day } from '../../services/allocationService'
import type { EquipmentCondition } from '../../services/hallsService'

export const conditionLabels: Record<EquipmentCondition, string> = {
  WORKING: 'Working',
  NEEDS_REPAIR: 'Needs repair',
  OUT_OF_ORDER: 'Out of order',
}

const SRI_LANKA = 'Asia/Colombo'

/** "20 Dec 2026, 08:00" */
export function whenText(instant: string): string {
  return new Intl.DateTimeFormat('en-GB', {
    timeZone: SRI_LANKA,
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).format(new Date(instant))
}

/**
 * The value of a datetime-local input ("2027-01-18T08:00"), which has no time zone, read as
 * Sri Lanka time and turned into the UTC instant the API wants.
 */
export function sriLankaInstant(local: string): string {
  return new Date(`${local}:00+05:30`).toISOString()
}

export type MaintenanceStatus = 'ACTIVE' | 'UPCOMING' | 'COMPLETED'

export function maintenanceStatus(startsAt: string, endsAt: string, now = new Date()): MaintenanceStatus {
  if (new Date(endsAt) <= now) return 'COMPLETED'
  return new Date(startsAt) <= now ? 'ACTIVE' : 'UPCOMING'
}

export const maintenanceStatusLabels: Record<MaintenanceStatus, string> = {
  ACTIVE: 'Active',
  UPCOMING: 'Upcoming',
  COMPLETED: 'Completed',
}

export const dayLabels: Record<Day, string> = {
  MONDAY: 'Monday',
  TUESDAY: 'Tuesday',
  WEDNESDAY: 'Wednesday',
  THURSDAY: 'Thursday',
  FRIDAY: 'Friday',
  SATURDAY: 'Saturday',
  SUNDAY: 'Sunday',
}

/** Monday first, Sunday last. */
export const dayOrder = Object.keys(dayLabels) as Day[]
