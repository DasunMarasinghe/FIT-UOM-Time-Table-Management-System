import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { downloadFile } from '../../services/apiClient'
import {
  createCalendarFeed,
  fetchCalendarFeed,
  revokeCalendarFeed,
} from '../../services/meService'
import type { CalendarFeedStatus } from '../../services/meService'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

function dateTime(value: string) {
  return new Date(value).toLocaleString('en-GB', {
    timeZone: 'Asia/Colombo',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  })
}

/** Links that open "add calendar from URL" in Google Calendar and Outlook. */
function subscribeLinks(url: string) {
  const webcal = url.replace(/^https?:\/\//, 'webcal://')
  return {
    google: `https://calendar.google.com/calendar/r?cid=${encodeURIComponent(webcal)}`,
    outlook: `https://outlook.live.com/calendar/0/addfromweb?url=${encodeURIComponent(url)}&name=${encodeURIComponent('UOM FIT Timetable')}`,
  }
}

/** Screen 37: subscribe to my timetable in a calendar app, or download a copy. */
export default function CalendarExportPage() {
  const { token } = useAuth()
  const [status, setStatus] = useState<CalendarFeedStatus | null>(null)
  /** The full link: the API shows it only once, right after it is made. */
  const [link, setLink] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    fetchCalendarFeed(token)
      .then((s) => {
        if (!cancelled) setStatus(s)
      })
      .catch((e: Error) => {
        if (!cancelled) setMessage({ kind: 'error', text: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token])

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setMessage(null)
    try {
      await action()
    } catch (e) {
      setMessage({ kind: 'error', text: (e as Error).message })
    } finally {
      setBusy(false)
    }
  }

  const generate = () =>
    run(async () => {
      const url = await createCalendarFeed(token!)
      setLink(url)
      setStatus({ active: true, createdAt: new Date().toISOString(), lastAccessedAt: null })
    })

  const revoke = () =>
    run(async () => {
      await revokeCalendarFeed(token!)
      setLink(null)
      setStatus({ active: false, createdAt: null, lastAccessedAt: null })
      setMessage({ kind: 'ok', text: 'The feed link was turned off. Calendars using it stop updating.' })
    })

  const download = () => run(() => downloadFile('/api/v1/me/calendar.ics', token!, 'my-timetable.ics'))

  const copy = () =>
    run(async () => {
      await navigator.clipboard.writeText(link!)
      setMessage({ kind: 'ok', text: 'Link copied.' })
    })

  const links = link ? subscribeLinks(link) : null

  return (
    <>
      <PageHeader
        title="Calendar Export"
        subtitle="Subscribe to your published timetable in a calendar application"
      />

      <div className="page-body coord-page">
        <section className="coord-card" aria-labelledby="feed-title">
          <h2 id="feed-title" className="coord-card-title page-section-head">
            My timetable calendar feed
          </h2>

          {!status && !message && <p role="status">Loading…</p>}

          {status && (
            <p className="coord-muted" style={{ marginBottom: 12 }}>
              {status.active
                ? `You have a feed link, made on ${dateTime(status.createdAt!)}${
                    status.lastAccessedAt ? `; last used by a calendar app on ${dateTime(status.lastAccessedAt)}` : ''
                  }.`
                : 'You have no feed link yet. Published classes only.'}
            </p>
          )}

          {link ? (
            <div className="coord-form">
              <label className="coord-field">
                <span>Personal calendar subscription URL</span>
                <div className="copy-row">
                  <input readOnly value={link} onFocus={(e) => e.target.select()} aria-label="Feed link" />
                  <button type="button" className="coord-button" onClick={copy} disabled={busy}>
                    Copy link
                  </button>
                </div>
              </label>
              <p className="page-note">
                Keep this link private: anyone with it can see your timetable. It is shown only
                now; to see a link again, make a new one (the old one then stops working).
              </p>
              <div className="coord-actions">
                <a className="coord-button" href={links!.google} target="_blank" rel="noreferrer">
                  Add to Google Calendar
                </a>
                <a className="coord-button" href={links!.outlook} target="_blank" rel="noreferrer">
                  Add to Outlook
                </a>
              </div>
            </div>
          ) : (
            status?.active && (
              <p className="coord-muted" style={{ marginBottom: 12 }}>
                For your privacy the link is not shown again. Make a new link to copy it; the old
                one stops working.
              </p>
            )
          )}

          {status && (
            <div className="coord-actions" style={{ marginTop: 16 }}>
              <button type="button" className="coord-button-primary" onClick={generate} disabled={busy}>
                {status.active ? 'Make a new feed link' : 'Generate feed link'}
              </button>
              <button type="button" className="coord-button" onClick={download} disabled={busy}>
                Download .ics
              </button>
              {status.active && (
                <button type="button" className="coord-button-danger" onClick={revoke} disabled={busy}>
                  Turn off feed link
                </button>
              )}
            </div>
          )}

          {message && (
            <p
              role={message.kind === 'error' ? 'alert' : 'status'}
              className={message.kind === 'error' ? 'coord-error' : 'coord-success'}
              style={{ marginTop: 12 }}
            >
              {message.text}
            </p>
          )}
        </section>

        <div className="page-grid-2">
          <section className="coord-card" aria-labelledby="how-title">
            <h2 id="how-title" className="coord-card-title page-section-head">
              Subscribe in Google Calendar or Outlook
            </h2>
            <ol className="steps">
              <li>Generate and copy your personal feed link.</li>
              <li>In your calendar app, add a calendar using a URL (&quot;From URL&quot; or &quot;Subscribe&quot;).</li>
              <li>Paste the link and subscribe to receive timetable updates.</li>
            </ol>
          </section>
          <section className="coord-card" aria-labelledby="updates-title">
            <h2 id="updates-title" className="coord-card-title page-section-head">
              Calendar updates
            </h2>
            <p className="coord-muted">
              How often the calendar refreshes depends on your calendar application (Google
              Calendar can take several hours). Your timetable on this site is always the
              current source for session changes. A downloaded .ics file is a one-off copy and
              does not update.
            </p>
          </section>
        </div>
      </div>
    </>
  )
}
