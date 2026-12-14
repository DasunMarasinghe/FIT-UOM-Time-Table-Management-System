import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { exportReport, fetchChanges, fetchUtilisation } from '../../services/reportsService'
import type {
  ChangeReport,
  ChangeRow,
  PeakHour,
  ReportFilter,
  ReportFormat,
  ReportName,
  UtilisationReport,
  Weekday,
} from '../../services/reportsService'
import SemesterPicker from '../coordinator/SemesterPicker'
import { hhmm, shortDate } from '../student/studentDates'
import { percent, useSemesters } from './useSemesters'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

const days: { key: Weekday; label: string }[] = [
  { key: 'MONDAY', label: 'Mon' },
  { key: 'TUESDAY', label: 'Tue' },
  { key: 'WEDNESDAY', label: 'Wed' },
  { key: 'THURSDAY', label: 'Thu' },
  { key: 'FRIDAY', label: 'Fri' },
]

const changeLabels: Record<ChangeRow['type'], string> = {
  CANCEL: 'Cancelled',
  RESCHEDULE: 'Rescheduled',
  RELOCATE: 'Relocated',
}

/** How many of the latest changes are listed (the CSV has them all). */
const LATEST = 15

/** 0-4: how dark a peak-hour cell is. */
function heat(value: number | null) {
  if (value === null || value === 0) return 0
  if (value < 25) return 1
  if (value < 50) return 2
  if (value < 75) return 3
  return 4
}

interface Data {
  key: string
  utilisation: UtilisationReport
  changes: ChangeReport
}

/** Screen 39: peak teaching hours, hall occupancy and timetable changes. */
export default function UtilisationReportPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const { semesters, error: semestersError } = useSemesters(token)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<{ key: string; message: string } | null>(null)
  const [exportError, setExportError] = useState<string | null>(null)

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''
  const from = params.get('from') ?? ''
  const to = params.get('to') ?? ''
  const filter: ReportFilter = { semesterId, from: from || undefined, to: to || undefined }
  const key = `${semesterId}|${from}|${to}`

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false
    const f: ReportFilter = { semesterId, from: from || undefined, to: to || undefined }

    Promise.all([fetchUtilisation(token, f), fetchChanges(token, f)])
      .then(([utilisation, changes]) => {
        if (!cancelled) setData({ key: `${semesterId}|${from}|${to}`, utilisation, changes })
      })
      .catch((e: Error) => {
        if (!cancelled) setError({ key: `${semesterId}|${from}|${to}`, message: e.message })
      })

    return () => {
      cancelled = true
    }
  }, [token, semesterId, from, to])

  function applyDates(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const next = new URLSearchParams({ semesterId })
    const f = String(form.get('from') ?? '')
    const t = String(form.get('to') ?? '')
    if (f) next.set('from', f)
    if (t) next.set('to', t)
    setParams(next)
  }

  async function download(report: ReportName, format: ReportFormat = 'csv') {
    setExportError(null)
    try {
      await exportReport(token!, report, filter, format)
    } catch (e) {
      setExportError((e as Error).message)
    }
  }

  const failed = error?.key === key ? error.message : null
  const ready = data?.key === key ? data : null

  return (
    <>
      <PageHeader
        title="Utilisation & Change Reports"
        subtitle="Inspect peak teaching hours, hall occupancy and timetable changes"
      />

      <div className="page-body coord-page">
        <div className="coord-toolbar">
          <div className="coord-filters">
            {semesters && semesters.length > 0 && (
              <SemesterPicker
                semesters={semesters}
                value={semesterId}
                onChange={(id) => setParams({ semesterId: id })}
              />
            )}
            <form className="coord-filters" onSubmit={applyDates} key={key} aria-label="Date range">
              <label className="coord-field">
                <span>From</span>
                <input type="date" name="from" defaultValue={from} />
              </label>
              <label className="coord-field">
                <span>To</span>
                <input type="date" name="to" defaultValue={to} />
              </label>
              <button type="submit" className="coord-button" style={{ alignSelf: 'flex-end' }}>
                Apply dates
              </button>
            </form>
          </div>
        </div>

        {(semestersError || failed || exportError) && (
          <p role="alert" className="coord-error">
            {semestersError ?? failed ?? exportError}
          </p>
        )}
        {semesterId && !ready && !failed && <p role="status">Loading reports…</p>}

        {ready && <Content data={ready} onExport={download} />}
      </div>
    </>
  )
}

function Content({ data, onExport }: { data: Data; onExport: (r: ReportName, format?: ReportFormat) => void }) {
  const { utilisation, changes } = data
  const period = utilisation.period

  const bands = [...new Map(utilisation.peakHours.map((p) => [`${p.from}-${p.to}`, p])).values()]
    .map((p) => ({ from: p.from, to: p.to }))
    .sort((a, b) => a.from.localeCompare(b.from))
  const cell = (day: Weekday, from: string): PeakHour | undefined =>
    utilisation.peakHours.find((p) => p.day === day && p.from === from)

  const latest = [...changes.changes]
    .sort((a, b) => b.changedAt.localeCompare(a.changedAt))
    .slice(0, LATEST)

  return (
    <>
      <p className="coord-muted">
        {period.semesterName}: {shortDate(period.from)} – {shortDate(period.to)} · Overall hall
        occupancy {percent(utilisation.usedPercent)}
      </p>

      <section className="coord-card" aria-labelledby="peak-title">
        <div className="page-section-head">
          <h2 id="peak-title" className="coord-card-title">
            Peak-hour occupancy
          </h2>
          <button type="button" className="coord-button" onClick={() => onExport('utilisation')}>
            Export spreadsheet
          </button>
          <button type="button" className="coord-button" onClick={() => onExport('utilisation', 'pdf')}>
            Export PDF
          </button>
        </div>
        <p className="coord-muted" style={{ marginBottom: 12 }}>
          Share of open hall time in use. Occupancy uses booked teaching hours against the hours
          the halls are open.
        </p>
        {bands.length === 0 ? (
          <p className="coord-muted">No hall hours in this period.</p>
        ) : (
          <div className="coord-table-wrapper">
            <table className="coord-table heat-table" aria-label="Peak-hour occupancy">
              <thead>
                <tr>
                  <th scope="col">Time</th>
                  {days.map((d) => (
                    <th key={d.key} scope="col">
                      {d.label}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {bands.map((band) => (
                  <tr key={band.from}>
                    <th scope="row">
                      {hhmm(band.from)}–{hhmm(band.to)}
                    </th>
                    {days.map((d) => {
                      const value = cell(d.key, band.from)?.usedPercent ?? null
                      return (
                        <td key={d.key} className={`heat-cell heat-${heat(value)}`}>
                          {percent(value)}
                        </td>
                      )
                    })}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <p className="heat-legend" aria-hidden="true">
          <span className="heat-1">Under 25%</span>
          <span className="heat-2">25–49%</span>
          <span className="heat-3">50–74%</span>
          <span className="heat-4">75% and over</span>
        </p>
      </section>

      <section className="coord-card" aria-labelledby="changes-title">
        <div className="page-section-head">
          <h2 id="changes-title" className="coord-card-title">
            Changes this semester
          </h2>
          <button type="button" className="coord-button" onClick={() => onExport('changes')}>
            Export spreadsheet
          </button>
          <button type="button" className="coord-button" onClick={() => onExport('changes', 'pdf')}>
            Export PDF
          </button>
        </div>

        <div className="coord-stats" style={{ gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', marginBottom: 16 }}>
          {[
            { label: 'Cancellations', value: changes.totals.cancellations },
            { label: 'Reschedules', value: changes.totals.reschedules },
            { label: 'Relocations', value: changes.totals.relocations },
          ].map((s) => (
            <article key={s.label} className="coord-card">
              <p className="coord-stat-value">{s.value}</p>
              <p className="coord-stat-label">{s.label}</p>
            </article>
          ))}
        </div>

        {changes.byWeek.length > 0 && (
          <div className="coord-table-wrapper" style={{ marginBottom: 16 }}>
            <table className="coord-table" aria-label="Changes by week">
              <thead>
                <tr>
                  <th scope="col">Week of</th>
                  <th scope="col">Cancelled</th>
                  <th scope="col">Rescheduled</th>
                  <th scope="col">Relocated</th>
                </tr>
              </thead>
              <tbody>
                {changes.byWeek.map((w) => (
                  <tr key={w.weekStart}>
                    <td>{shortDate(w.weekStart)}</td>
                    <td>{w.counts.cancellations}</td>
                    <td>{w.counts.reschedules}</td>
                    <td>{w.counts.relocations}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <h3 className="coord-day-title" style={{ marginBottom: 8 }}>
          Latest changes
        </h3>
        {latest.length === 0 ? (
          <p className="coord-muted">No timetable changes in this period.</p>
        ) : (
          <div className="coord-table-wrapper">
            <table className="coord-table" aria-label="Latest changes">
              <thead>
                <tr>
                  <th scope="col">Class</th>
                  <th scope="col">Was</th>
                  <th scope="col">Change</th>
                  <th scope="col">Reason</th>
                  <th scope="col">By</th>
                </tr>
              </thead>
              <tbody>
                {latest.map((c, i) => (
                  <tr key={`${c.changedAt}-${i}`}>
                    <td>
                      <strong>{c.subjectCode}</strong> · {c.batchName}
                      <br />
                      <span className="coord-muted">{c.lecturerName}</span>
                    </td>
                    <td>
                      {shortDate(c.date)}, {hhmm(c.startTime)} · {c.hallName}
                    </td>
                    <td>
                      {changeLabels[c.type]}
                      {c.type === 'RESCHEDULE' && c.newDate && c.newStartTime && (
                        <> to {shortDate(c.newDate)}, {hhmm(c.newStartTime)}</>
                      )}
                      {c.newHallName && c.type !== 'CANCEL' && <> · {c.newHallName}</>}
                    </td>
                    <td>{c.reason}</td>
                    <td>{c.changedBy}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  )
}
