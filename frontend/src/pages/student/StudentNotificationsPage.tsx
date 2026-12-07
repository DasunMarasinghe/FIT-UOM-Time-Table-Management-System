import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { fetchNotices } from '../../services/studentService'
import type { Notice } from '../../services/studentService'
import './StudentPages.css'

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; notices: Notice[] }

export default function StudentNotificationsPage() {
  const { token } = useAuth()
  const [state, setState] = useState<State>({ status: 'loading' })

  useEffect(() => {
    if (!token) return
    let cancelled = false

    fetchNotices(token)
      .then((notices) => {
        if (!cancelled) setState({ status: 'ready', notices })
      })
      .catch((error: Error) => {
        if (!cancelled) setState({ status: 'error', message: error.message })
      })

    return () => {
      cancelled = true
    }
  }, [token])

  return (
    <>
      <PageHeader title="Notifications" subtitle="Timetable changes and notices for you" />

      <div className="page-body student-page">
        {state.status === 'loading' && <p role="status">Loading notifications…</p>}

        {state.status === 'error' && (
          <p role="alert" className="student-error">
            {state.message}
          </p>
        )}

        {state.status === 'ready' && (
          <section className="student-card student-section" aria-label="Notifications">
            {state.notices.length === 0 ? (
              <p className="student-empty">You have no notifications.</p>
            ) : (
              <ul className="student-notices">
                {state.notices.map((notice) => (
                  <li key={notice.id} className={notice.readAt ? undefined : 'student-notice-unread'}>
                    <p className="student-notice-title">
                      {notice.title}
                      {!notice.readAt && <span className="student-badge">New</span>}
                    </p>
                    <p>{notice.body}</p>
                    <p className="student-notice-date">
                      {new Date(notice.createdAt).toLocaleString('en-GB', {
                        timeZone: 'Asia/Colombo',
                        dateStyle: 'medium',
                        timeStyle: 'short',
                      })}
                    </p>
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}
      </div>
    </>
  )
}
