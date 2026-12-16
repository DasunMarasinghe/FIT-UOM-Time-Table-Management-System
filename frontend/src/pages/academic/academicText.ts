import type { CalendarEventType, SemesterStatus, WeekPattern } from '../../services/academicService'

export const statusLabels: Record<SemesterStatus, string> = {
  DRAFT: 'Draft',
  ACTIVE: 'Active',
  CLOSED: 'Closed',
}

export const weekPatternLabels: Record<WeekPattern, string> = {
  WEEKLY: 'Weekly',
  ODD_EVEN: 'Odd and even weeks',
}

export const eventTypeLabels: Record<CalendarEventType, string> = {
  HOLIDAY: 'Holiday',
  EXAM_WEEK: 'Exam week',
  STUDY_WEEK: 'Study week',
}
