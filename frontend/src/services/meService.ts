// The signed-in person's own data: profile, passwords, calendar feed, notification
// preferences, and the lecturer's timetable and dashboard
// (backend: ProfileController, AuthController, CalendarController, NotificationsController,
// MyTimetableController).

import { apiCall } from './apiClient'

// ---------- Profile and passwords ----------

export interface Profile {
  id: string
  email: string
  fullName: string
  phoneNumber: string | null
  roles: string[]
  department: string | null
  batchName: string | null
  lecturerId: string | null
  lecturerTitle: string | null
}

export function fetchProfile(token: string) {
  return apiCall<Profile>('/api/v1/me/profile', token)
}

export function updateProfile(token: string, fullName: string, phoneNumber: string) {
  return apiCall<Profile>('/api/v1/me/profile', token, {
    method: 'PUT',
    body: { fullName, phoneNumber: phoneNumber.trim() || null },
  })
}

export function changePassword(token: string, currentPassword: string, newPassword: string) {
  return apiCall<void>('/api/auth/change-password', token, {
    method: 'POST',
    body: { currentPassword, newPassword },
  })
}

/** Emails a reset link if the account exists. The answer is the same either way. */
export function requestPasswordReset(email: string) {
  return apiCall<void>('/api/auth/forgot-password', null, { method: 'POST', body: { email } })
}

export function resetPassword(email: string, token: string, newPassword: string) {
  return apiCall<void>('/api/auth/reset-password', null, {
    method: 'POST',
    body: { email, token, newPassword },
  })
}

// ---------- Notification preferences (Member 5's endpoint) ----------

export interface NotificationPreferences {
  timetableChanges: boolean
  requestDecisions: boolean
  classReminders: boolean
  emailEnabled: boolean
}

export function fetchNotificationPreferences(token: string) {
  return apiCall<NotificationPreferences>('/api/v1/me/notification-preferences', token)
}

export function saveNotificationPreferences(token: string, preferences: NotificationPreferences) {
  return apiCall<NotificationPreferences>('/api/v1/me/notification-preferences', token, {
    method: 'PUT',
    body: preferences,
  })
}

// ---------- Calendar feed ----------

export interface CalendarFeedStatus {
  active: boolean
  createdAt: string | null
  lastAccessedAt: string | null
}

export function fetchCalendarFeed(token: string) {
  return apiCall<CalendarFeedStatus>('/api/v1/me/calendar-feed', token)
}

/** A new private link (any earlier one stops working). Returns the full URL. */
export async function createCalendarFeed(token: string, origin = window.location.origin) {
  const { path } = await apiCall<{ path: string }>('/api/v1/me/calendar-feed', token, {
    method: 'POST',
  })
  return `${origin}${path}`
}

export function revokeCalendarFeed(token: string) {
  return apiCall<void>('/api/v1/me/calendar-feed', token, { method: 'DELETE' })
}

// ---------- My timetable and the lecturer dashboard ----------

export type SessionType = 'LECTURE' | 'LAB' | 'TUTORIAL'
export type OccurrenceStatus = 'SCHEDULED' | 'CANCELLED' | 'MOVED'
export type ChangeType = 'CANCEL' | 'RESCHEDULE' | 'RELOCATE'

export interface ClassChangeNote {
  type: ChangeType
  reason: string
  previousDate: string
  previousStartTime: string
  previousEndTime: string
  previousHallName: string
  changedAt: string
}

/** One dated class. Dates and times are Sri Lanka time. */
export interface MyClass {
  occurrenceId: string
  date: string
  startTime: string
  endTime: string
  subjectCode: string
  subjectName: string
  sessionType: SessionType
  source: 'TIMETABLE' | 'EXTRA' | 'MAKEUP' | 'REVISION' | 'EXAM'
  batchId: string
  batchName: string
  groupNumber: number | null
  lecturerName: string
  hallName: string
  isOnline: boolean
  status: OccurrenceStatus
  changedRecently: boolean
  change: ClassChangeNote | null
}

export interface MyTimetable {
  view: 'NONE' | 'BATCH' | 'LECTURER' | 'HALLS'
  weekStart: string
  days: { date: string; classes: MyClass[] }[]
  movedAway: MyClass[]
}

export interface PersonalDashboard {
  today: string
  todayClasses: MyClass[]
  nextClass: MyClass | null
  classesThisWeek: number
  hoursThisWeek: number
  changesThisWeek: MyClass[]
  pendingRequests: number
  requestsNeedingNewTime: number
  unreadNotifications: number
}

/**
 * The week containing the date ("YYYY-MM-DD"); this week when left out.
 * halls: the hall pages, so a hall manager who also teaches sees the halls, not their own classes.
 */
export function fetchMyTimetable(token: string, week?: string, halls = false) {
  const params = new URLSearchParams({ ...(week ? { week } : {}), ...(halls ? { halls: 'true' } : {}) })
  const query = params.size > 0 ? `?${params}` : ''
  return apiCall<MyTimetable>(`/api/v1/me/timetable${query}`, token)
}

export function fetchLecturerDashboard(token: string) {
  return apiCall<PersonalDashboard>('/api/v1/dashboard/lecturer', token)
}

// ---------- Administrator dashboard ----------

export interface AdminDashboard {
  userAccounts: number
  subjects: number
  batches: number
  halls: number
  roles: number
  degreeProgrammes: number
  lecturers: number
  activeSemester: { id: string; name: string } | null
  availableHalls: number
  hallsUnderMaintenance: number
}

export function fetchAdminDashboard(token: string) {
  return apiCall<AdminDashboard>('/api/v1/dashboard/admin', token)
}
