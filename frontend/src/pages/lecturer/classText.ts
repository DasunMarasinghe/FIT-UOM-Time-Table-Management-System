import type { MyClass, SessionType } from '../../services/meService'
import { hhmm, shortDate } from '../student/studentDates'

const typeLabels: Record<SessionType, string> = {
  LECTURE: 'Lecture',
  LAB: 'Lab',
  TUTORIAL: 'Tutorial',
}

/** "Lecture", "Lab · G2" */
export function classType(c: MyClass) {
  const type = typeLabels[c.sessionType] ?? c.sessionType
  return c.groupNumber !== null ? `${type} · G${c.groupNumber}` : type
}

export function classTime(c: MyClass) {
  return `${hhmm(c.startTime)}–${hhmm(c.endTime)}`
}

export function classPlace(c: MyClass) {
  return c.isOnline ? 'Online' : c.hallName
}

export function statusLabel(c: MyClass) {
  if (c.status === 'CANCELLED') return 'Cancelled'
  if (c.status === 'MOVED') return 'Moved'
  return 'Scheduled'
}

/** What changed, e.g. "Moved from 12 Jan 2027, 08:15 (Hall 01): Lecturer unwell". */
export function changeText(c: MyClass): string | null {
  if (!c.change) return null
  const { type, reason, previousDate, previousStartTime, previousHallName } = c.change
  const was = `${shortDate(previousDate)}, ${hhmm(previousStartTime)} (${previousHallName})`
  const what =
    type === 'CANCEL' ? 'Cancelled' : type === 'RELOCATE' ? `Hall changed from ${previousHallName}` : `Moved from ${was}`
  return reason ? `${what}: ${reason}` : what
}
