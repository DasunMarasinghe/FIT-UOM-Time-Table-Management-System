import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { apiCall } from '../../services/apiClient'
import '../coordinator/CoordinatorPages.css'
import './SecurityPage.css'

type Session = {
  id: string
  userId: string
  username: string
  ipAddress: string | null
  start: number
  lastAccess: number
}
type Login = {
  time: number
  username: string | null
  ipAddress: string | null
  success: boolean
  error: string | null
}
type View = 'sessions' | 'logins'
type Result = { items: (Session | Login)[]; hasNext: boolean }
const time = (ms: number) => new Date(ms).toLocaleString('en-GB', { timeZone: 'Asia/Colombo' })

export default function SecurityPage() {
  const { token, mode } = useAuth()
  const [view, setView] = useState<View>('sessions')
  const [page, setPage] = useState(1)
  const [refresh, setRefresh] = useState(0)
  const [data, setData] = useState<{ key: string; result?: Result; error?: string }>()
  const [ending, setEnding] = useState(false)
  const [message, setMessage] = useState('')
  const key = [view, page, refresh].join('/')
  const current = data?.key === key ? data : undefined

  useEffect(() => {
    if (!token || mode !== 'keycloak') return
    let cancelled = false
    apiCall<Result>(`/api/v1/security/${view}?page=${page}`, token)
      .then((result) => {
        if (cancelled) return
        if (page > 1 && !result.items.length) setPage(page - 1)
        else setData({ key, result })
      })
      .catch((error: Error) => {
        if (!cancelled) setData({ key, error: error.message })
      })
    return () => { cancelled = true }
  }, [key, mode, page, token, view])

  async function end(session: Session) {
    if (!window.confirm(`End the session for ${session.username} started at ${time(session.start)}? This can also sign them out of other apps using this session.`)) return
    setEnding(true)
    try {
      await apiCall(`/api/v1/security/sessions/${session.userId}/${session.id}`, token, { method: 'DELETE' })
      setMessage('Session ended. An issued access token may remain valid for up to five minutes.')
      setRefresh((n) => n + 1)
    } catch (error) {
      setMessage(error instanceof Error ? error.message : 'Could not end the session.')
    } finally {
      setEnding(false)
    }
  }

  return (
    <>
      <PageHeader title="Security" subtitle="Timetable sign-ins and active Keycloak sessions" />
      <div className="page-body coord-page">
        <section className="coord-card security-panel" aria-label="Account security">
          {mode !== 'keycloak' ? <p>Session management and login history require Keycloak sign-in.</p> : (
            <>
              <div className="security-tabs">
                {(['sessions', 'logins'] as const).map((tab) => (
                  <button type="button" className="coord-button" key={tab} disabled={ending}
                    aria-pressed={view === tab} onClick={() => { setView(tab); setPage(1); setMessage('') }}>
                    {tab === 'sessions' ? 'Active sessions' : 'Login history'}
                  </button>
                ))}
                <button type="button" className="coord-button" disabled={ending} onClick={() => setRefresh((n) => n + 1)}>Refresh</button>
              </div>
              <p className="coord-muted">
                {view === 'sessions' ? 'A signed-in session can be idle.' : 'Successful and failed sign-ins are kept for 30 days.'} Times are in Sri Lanka time.
              </p>
              {message && <p role="status">{message}</p>}
              {!current && <p role="status">Loading…</p>}
              {current?.error && <p role="alert">{current.error}</p>}
              {current?.result && (current.result.items.length === 0
                ? <p>{view === 'sessions' ? 'No active sessions.' : 'No sign-ins recorded yet.'}</p>
                : <>
                  <div className="coord-table-wrapper">
                    <table className="coord-table">
                      <thead><tr>
                        <th>Account</th><th>IP address</th>
                        {view === 'sessions'
                          ? <><th>Started</th><th>Last active</th><th>Action</th></>
                          : <><th>Time</th><th>Result</th><th>Reason</th></>}
                      </tr></thead>
                      <tbody>
                        {current.result.items.map((row, index) => (
                          <tr key={'id' in row ? row.id : row.time + '-' + index}>
                            <td>{row.username ?? 'Unknown'}</td><td>{row.ipAddress ?? '—'}</td>
                            {'id' in row ? <>
                              <td>{time(row.start)}</td><td>{time(row.lastAccess)}</td>
                              <td><button className="coord-button" disabled={ending} onClick={() => void end(row)}>End session</button></td>
                            </> : <>
                              <td>{time(row.time)}</td><td className={row.success ? 'security-ok' : 'security-failed'}>{row.success ? 'Success' : 'Failed'}</td>
                              <td>{row.error?.replaceAll('_', ' ') ?? '—'}</td>
                            </>}
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                  <nav className="list-pagination" aria-label="Security pages">
                    <button disabled={ending || page === 1} onClick={() => setPage(page - 1)}>Previous</button>
                    Page {page}
                    <button disabled={ending || !current.result.hasNext} onClick={() => setPage(page + 1)}>Next</button>
                  </nav>
                </>)}
            </>
          )}
        </section>
      </div>
    </>
  )
}
