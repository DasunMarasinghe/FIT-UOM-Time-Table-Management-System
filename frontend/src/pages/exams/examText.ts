import type { ExamStatus, ExamWeekday, VenueType } from '../../services/examsService'
import type { Semester } from '../../services/timetableService'
import { addDays, mondayOf } from '../student/studentDates'

export const examLengths = [60, 90, 120] as const

/** 60 -> "1 h", 90 -> "1 h 30 min" */
export function lengthLabel(minutes: number) {
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return [h ? `${h} h` : '', m ? `${m} min` : ''].filter(Boolean).join(' ')
}

export const venueLabels: Record<VenueType, string> = {
  LECTURE_HALL: 'Lecture halls',
  COMPUTER_LAB: 'IT labs',
}

export const venueHints: Record<VenueType, string> = {
  LECTURE_HALL: 'Written papers in large halls; the batch usually needs fewer rooms.',
  COMPUTER_LAB: 'Practical or online papers at a computer.',
}

/** "3 labs", "1 hall" */
export function roomCount(venue: VenueType, count: number) {
  const noun = venue === 'COMPUTER_LAB' ? 'lab' : 'hall'
  return `${count} ${noun}${count === 1 ? '' : 's'}`
}

export const weekdayLabels: Record<ExamWeekday, string> = {
  MONDAY: 'Mon',
  TUESDAY: 'Tue',
  WEDNESDAY: 'Wed',
  THURSDAY: 'Thu',
  FRIDAY: 'Fri',
}

/** A scheduled exam that has ended is shown as completed. */
export type ExamState = 'SCHEDULED' | 'COMPLETED' | 'CANCELLED'

export function examState(exam: { status: ExamStatus; date: string; endTime: string }, today: string, timeNow: string): ExamState {
  if (exam.status === 'CANCELLED') return 'CANCELLED'
  return exam.date < today || (exam.date === today && exam.endTime <= timeNow) ? 'COMPLETED' : 'SCHEDULED'
}

export const stateLabels: Record<ExamState, string> = {
  SCHEDULED: 'Scheduled',
  COMPLETED: 'Completed',
  CANCELLED: 'Cancelled',
}

export const stateBadges: Record<ExamState, string> = {
  SCHEDULED: 'coord-badge coord-badge-ok',
  COMPLETED: 'coord-badge',
  CANCELLED: 'coord-badge coord-badge-blocking',
}

/** "Tue 3 Nov 2026" */
export function examDate(date: string) {
  const [y, m, d] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('en-GB', {
    timeZone: 'UTC',
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  }).replace(',', '')
}

export interface TeachingWeek {
  number: number
  monday: string
  friday: string
  /** "Week 6 (7 Dec)" */
  label: string
}

/** The semester's weeks, Monday to Friday; week 1 holds the start date. */
export function semesterWeeks(semester: Pick<Semester, 'startDate' | 'endDate'>): TeachingWeek[] {
  const weeks: TeachingWeek[] = []
  for (let monday = mondayOf(semester.startDate), n = 1; monday <= semester.endDate; monday = addDays(monday, 7), n++) {
    const [, month, day] = monday.split('-').map(Number)
    const short = new Date(Date.UTC(2000, month - 1, day)).toLocaleDateString('en-GB', {
      timeZone: 'UTC',
      day: 'numeric',
      month: 'short',
    })
    weeks.push({ number: n, monday, friday: addDays(monday, 4), label: `Week ${n} (${short})` })
  }
  return weeks
}

/** The longest search the API takes: ten weeks. */
export const maxSearchWeeks = 10
