// The signed-in person's in-app notifications (backend: NotificationsController).
import { apiCall } from './apiClient'

export interface AppNotification {
  id: string
  type: string
  title: string
  body: string
  link: string | null
  createdAt: string
  readAt: string | null
}

export interface NotificationPageResult {
  items: AppNotification[]
  total: number
}

export const PAGE_SIZE = 20

/** Newest first. */
export function listNotifications(token: string, page: number, unreadOnly: boolean) {
  const query = new URLSearchParams({ page: String(page), pageSize: String(PAGE_SIZE) })
  if (unreadOnly) query.set('unreadOnly', 'true')
  return apiCall<NotificationPageResult>(`/api/v1/notifications?${query}`, token)
}

export function markNotificationRead(token: string, id: string) {
  return apiCall<void>(`/api/v1/notifications/${id}/read`, token, { method: 'POST' })
}

export function markAllNotificationsRead(token: string) {
  return apiCall<{ marked: number }>('/api/v1/notifications/read-all', token, { method: 'POST' })
}
