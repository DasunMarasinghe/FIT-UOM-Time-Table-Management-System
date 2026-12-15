import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'
import {
  PAGE_SIZE,
  listNotifications,
  markAllNotificationsRead,
  markNotificationRead,
} from '../../services/notificationsService'
import type { AppNotification } from '../../services/notificationsService'
import type { User } from '../../services/authService'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

interface Loaded {
  key: string
  items: AppNotification[]
  total: number
}

/** The API links a request as "/requests/{id}"; open the person's own list of requests instead. */
function pageFor(link: string, user: User | null) {
  if (!link.startsWith('/requests')) return link
  if (hasRole(user, Roles.Coordinator) || hasRole(user, Roles.Admin)) return '/coordinator/requests'
  if (hasRole(user, Roles.Lecturer)) return '/lecturer/requests'
  return '/student/requests'
}

const when = (iso: string) =>
  new Date(iso).toLocaleString('en-GB', { timeZone: 'Asia/Colombo', dateStyle: 'medium', timeStyle: 'short' })

/** Notifications for staff: read them, open what they are about, and mark them as read. */
export default function NotificationsPage() {
  const { token, user } = useAuth()
  const [unreadOnly, setUnreadOnly] = useState(false)
  const [pages, setPages] = useState(1)
  const [reload, setReload] = useState(0)
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [error, setError] = useState<string | null>(null)

  const key = `${unreadOnly}|${pages}|${reload}`

  useEffect(() => {
    if (!token) return
    let stopped = false
    Promise.all(Array.from({ length: pages }, (_, i) => listNotifications(token, i + 1, unreadOnly)))
      .then((results) => {
        if (stopped) return
        setLoaded({ key, items: results.flatMap((r) => r.items), total: results[0].total })
        setError(null)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, unreadOnly, pages, key])

  async function act(action: () => Promise<unknown>) {
    setError(null)
    try {
      await action()
      setReload((n) => n + 1)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  // The previous list stays on screen while the next one loads.
  const items = loaded?.items ?? []

  return (
    <>
      <PageHeader title="Notifications" subtitle="Timetable changes, request decisions and class reminders" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!loaded && !error && <p role="status">Loading notifications…</p>}

        {loaded && (
          <section className="coord-card" aria-labelledby="notifications-title">
            <div className="coord-card-head">
              <h2 id="notifications-title" className="coord-card-title">
                Your notifications
              </h2>
              <button
                type="button"
                className="coord-button"
                disabled={!items.some((n) => !n.readAt)}
                onClick={() => void act(() => markAllNotificationsRead(token!))}
              >
                Mark all as read
              </button>
            </div>

            <label className="coord-field coord-field-check">
              <input
                type="checkbox"
                checked={unreadOnly}
                onChange={(e) => {
                  setUnreadOnly(e.target.checked)
                  setPages(1)
                }}
              />
              <span>Unread only</span>
            </label>

            {items.length === 0 ? (
              <p className="coord-muted">{unreadOnly ? 'You have no unread notifications.' : 'You have no notifications.'}</p>
            ) : (
              <ul className="settings-list">
                {items.map((n) => (
                  <li key={n.id}>
                    <div>
                      <strong>{n.title}</strong>
                      {!n.readAt && <span className="coord-badge coord-badge-info"> New</span>}
                      <p>{n.body}</p>
                      <p className="coord-muted">{when(n.createdAt)}</p>
                    </div>
                    <div>
                      {n.link && (
                        <Link
                          to={pageFor(n.link, user)}
                          className="coord-link"
                          aria-label={`Open ${n.title}`}
                          onClick={() => {
                            if (!n.readAt) void markNotificationRead(token!, n.id).catch(() => {})
                          }}
                        >
                          Open
                        </Link>
                      )}
                      {!n.readAt && (
                        <button
                          type="button"
                          className="coord-link-button"
                          aria-label={`Mark ${n.title} as read`}
                          onClick={() => void act(() => markNotificationRead(token!, n.id))}
                        >
                          Mark as read
                        </button>
                      )}
                    </div>
                  </li>
                ))}
              </ul>
            )}

            {loaded.total > pages * PAGE_SIZE && (
              <button type="button" className="coord-button" onClick={() => setPages((p) => p + 1)}>
                Show older
              </button>
            )}
          </section>
        )}
      </div>
    </>
  )
}
