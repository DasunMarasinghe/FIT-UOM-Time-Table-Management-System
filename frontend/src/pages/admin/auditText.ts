// Readable words for the audit log's codes.
import type { AuditAction, AuditEntry } from '../../services/auditService'

/** Must match AuditInterceptor.Audited in the backend. */
export const entityTypeLabels: Record<string, string> = {
  USER_ACCOUNT: 'User account',
  USER_ROLE: 'User role',
  DEPARTMENT: 'Department',
  DEGREE_PROGRAMME: 'Degree programme',
  BATCH: 'Batch',
  SUBJECT: 'Subject',
  SEMESTER: 'Semester',
  CALENDAR_EVENT: 'Calendar event',
  LECTURER: 'Lecturer',
  OFFERING: 'Offering',
  BUILDING: 'Building',
  HALL: 'Hall',
  EQUIPMENT: 'Equipment',
  HALL_EQUIPMENT: 'Hall equipment',
  HALL_AVAILABILITY: 'Hall opening hours',
  HALL_MAINTENANCE: 'Hall maintenance',
  LECTURER_AVAILABILITY: 'Lecturer availability',
  ALLOCATION: 'Lecturer allocation',
  SESSION: 'Weekly session',
  CLASS_CHANGE: 'Class change',
  CLASS_REQUEST: 'Class request',
  CA_EXAM: 'CA exam',
}

export const actionLabels: Record<AuditAction, string> = {
  CREATE: 'Created',
  UPDATE: 'Changed',
  DELETE: 'Deleted',
}

export const entityTypeLabel = (type: string) => entityTypeLabels[type] ?? type

/** "MaxWeeklyHours" -> "Max weekly hours", "BatchId" -> "Batch". */
export function fieldLabel(field: string) {
  const words = field
    .replace(/Id$/, '')
    .replace(/([a-z])([A-Z])/g, '$1 $2')
    .toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

export const auditTime = (iso: string) =>
  new Date(iso).toLocaleString('en-GB', { timeZone: 'Asia/Colombo', dateStyle: 'medium', timeStyle: 'short' })

/** One line, e.g. "Changed hall: Lab 01". */
export const auditSummary = (e: AuditEntry) =>
  `${actionLabels[e.action]} ${entityTypeLabel(e.entityType).replace(/^[A-Z](?=[a-z])/, (c) => c.toLowerCase())}: ${e.entityName}`
