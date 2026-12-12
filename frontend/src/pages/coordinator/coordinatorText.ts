import type {
  FixKind,
  Recurrence,
  Semester,
  Session,
  SessionType,
  Weekday,
} from '../../services/timetableService'
import { shortDate } from '../student/studentDates'

export const dayLabels: Record<Weekday, string> = {
  MONDAY: 'Monday',
  TUESDAY: 'Tuesday',
  WEDNESDAY: 'Wednesday',
  THURSDAY: 'Thursday',
  FRIDAY: 'Friday',
}

export const typeLabels: Record<SessionType, string> = {
  LECTURE: 'Lecture',
  LAB: 'Lab',
  TUTORIAL: 'Tutorial',
}

export const recurrenceLabels: Record<Recurrence, string> = {
  WEEKLY: 'Every week',
  ODD_WEEKS: 'Odd weeks',
  EVEN_WEEKS: 'Even weeks',
  ONCE: 'Once',
}

export const fixKindLabels: Record<FixKind, string> = {
  OTHER_HALL: 'Another hall',
  OTHER_TIME_SAME_DAY: 'Another time, same day',
  OTHER_DAY: 'Another day',
  ONE_CLASS: 'Move one class',
}

/** "IN2101 · IT 2024 Batch · G1 · Dr. Perera · Lecture Hall 01" */
export function sessionLabel(s: Session) {
  return [
    s.subjectCode,
    s.batchName,
    ...(s.groupNumber !== null ? [`G${s.groupNumber}`] : []),
    s.lecturerName,
    s.isOnline ? 'Online' : s.hallName,
  ].join(' · ')
}

/** "Monday 08:15–10:15 · Every week · Lecture · 14 classes" */
export function sessionWhen(s: Session) {
  const time = `${toInputTime(s.startTime)}–${toInputTime(s.endTime)}`
  const repeat = s.recurrence === 'ONCE' && s.onceDate ? `Once on ${shortDate(s.onceDate)}` : recurrenceLabels[s.recurrence]
  const classes = `${s.classCount} ${s.classCount === 1 ? 'class' : 'classes'}`
  return `${dayLabels[s.dayOfWeek]} ${time} · ${repeat} · ${typeLabels[s.sessionType]} · ${classes}`
}

/** "2026/2027 · Semester 1 (active)" */
export function semesterLabel(s: Semester) {
  const status = s.status === 'ACTIVE' ? ' (active)' : s.status === 'CLOSED' ? ' (closed)' : ''
  return `${s.academicYear} · Semester ${s.number}${status}`
}

/** "HALL_TOO_SMALL" -> "Hall too small" */
export function codeLabel(code: string) {
  const words = code.toLowerCase().split('_').join(' ')
  return words.charAt(0).toUpperCase() + words.slice(1)
}

/** API time "08:15:00" -> time input value "08:15". */
export function toInputTime(time: string) {
  return time.slice(0, 5)
}

/** Time input value "08:15" -> API time "08:15:00". */
export function toApiTime(time: string) {
  return time.length === 5 ? `${time}:00` : time
}

/** Minutes between two "HH:MM" or "HH:MM:SS" times. */
export function minutesBetween(start: string, end: string) {
  const minutes = (t: string) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5))
  return minutes(end) - minutes(start)
}
