import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  exportReport,
  fetchChanges,
  fetchUtilisation,
  fetchWorkload,
} from '../../services/reportsService'
import type {
  ChangeReport,
  ReportName,
  UtilisationReport,
  WorkloadReport,
} from '../../services/reportsService'
import { listUnscheduled } from '../../services/timetableService'
import SemesterPicker from '../coordinator/SemesterPicker'
import { shortDate } from '../student/studentDates'
import { hours, percent, useSemesters } from './useSemesters'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

interface Data {
  key: string
  workload: WorkloadReport
  utilisation: UtilisationReport
  changes: ChangeReport
  unscheduled: number
}

/** Screen 07: workload, hall utilisation and timetable completeness for a semester. */
export default function ReportsPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const { semesters, error: semestersError } = useSemesters(token)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<{ key: string; message: string } | null>(null)
  const [exportError, setExportError] = useState<string | null>(null)

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false

    Promise.all([
      fetchWorkload(token, semesterId),
      fetchUtilisation(token, { semesterId }),
      fetchChanges(token, { semesterId }),
      listUnscheduled(token, semesterId),
    ])
      .then(([workload, utilisation, changes, unscheduled]) => {
        if (!cancelled)
          setData({ key: semesterId, workload, utilisation, changes, unscheduled: unscheduled.length })
      })
      .catch((e: Error) => {
        if (!cancelled) setError({ key: semesterId, message: e.message })
      })

    return () => {
      cancelled = true
    }
  }, [token, semesterId])

  async function download(report: ReportName) {
    setExportError(null)
    try {
      await exportReport(token!, report, { semesterId })
    } catch (e) {
      setExportError((e as Error).message)
    }
  }

  const failed = error?.key === semesterId ? error.message : null
  const ready = data?.key === semesterId ? data : null

  return (
    <>
      <PageHeader
        title="Reports"
        subtitle="Monitor workload, hall utilisation and timetable completeness"
      />

      <div className="page-body coord-page">
        <div className="coord-toolbar">
          {semesters && semesters.length > 0 && (
            <SemesterPicker
              semesters={semesters}
              value={semesterId}
              onChange={(id) => setParams({ semesterId: id })}
            />
          )}
          <Link to={`/reports/utilisation${semesterId ? `?semesterId=${semesterId}` : ''}`} className="coord-link">
            Utilisation &amp; change reports →
          </Link>
        </div>

        {(semestersError || failed) && (
          <p role="alert" className="coord-error">
            {semestersError ?? failed}
          </p>
        )}
        {semesters?.length === 0 && <p className="coord-muted">There are no semesters yet.</p>}
        {exportError && (
          <p role="alert" className="coord-error">
            {exportError}
          </p>
        )}

        {semesterId && !ready && !failed && <p role="status">Loading reports…</p>}

        {ready && <Content data={ready} onExport={download} />}
      </div>
    </>
  )
}

function Content({ data, onExport }: { data: Data; onExport: (r: ReportName) => void }) {
  const { workload, utilisation, changes } = data
  const teaching = workload.lecturers.filter((l) => l.plannedWeeklyHours > 0)
  const changeTotal =
    changes.totals.cancellations + changes.totals.reschedules + changes.totals.relocations

  const stats = [
    { label: 'Lecturers with teaching', value: String(teaching.length) },
    { label: 'Unscheduled subjects', value: String(data.unscheduled), alert: data.unscheduled > 0 },
    { label: 'Hall occupancy', value: percent(utilisation.usedPercent) },
    { label: 'Session changes', value: String(changeTotal) },
  ]

  const byLoad = [...workload.lecturers].sort((a, b) => b.loadPercent - a.loadPercent)

  return (
    <>
      <p className="coord-muted">
        {workload.period.semesterName}: {shortDate(workload.period.from)} – {shortDate(workload.period.to)}
      </p>

      <section aria-label="Summary" className="coord-stats">
        {stats.map((s) => (
          <article key={s.label} className={`coord-card${s.alert ? ' coord-stat-alert' : ''}`}>
            <p className="coord-stat-value">{s.value}</p>
            <p className="coord-stat-label">{s.label}</p>
          </article>
        ))}
      </section>

      <section className="coord-card" aria-labelledby="workload-title">
        <div className="page-section-head">
          <h2 id="workload-title" className="coord-card-title">
            Lecturer workload
          </h2>
          <button type="button" className="coord-button" onClick={() => onExport('workload')}>
            Export spreadsheet
          </button>
        </div>
        {byLoad.length === 0 ? (
          <p className="coord-muted">No lecturers yet.</p>
        ) : (
          <ul className="bar-list" aria-label="Weekly hours against each lecturer's maximum">
            {byLoad.map((l) => (
              <li key={l.lecturerId} className="bar-row">
                <span>
                  {l.lecturerName} <span className="coord-muted">· {l.departmentCode}</span>
                </span>
                <span className="bar-track" aria-hidden="true">
                  <span
                    className={`bar-fill${l.status === 'OVER' ? ' bar-fill-over' : l.status === 'NEAR' ? ' bar-fill-near' : ''}`}
                    style={{ width: `${Math.min(l.loadPercent, 100)}%`, display: 'block' }}
                  />
                </span>
                <span className="bar-value">
                  {hours(l.plannedWeeklyHours)} / {l.maxWeeklyHours} h
                  {l.status !== 'OK' && (
                    <span className={`coord-badge ${l.status === 'OVER' ? 'coord-badge-blocking' : 'coord-badge-warning'}`} style={{ marginLeft: 6 }}>
                      {l.status === 'OVER' ? 'Over' : 'Near'}
                    </span>
                  )}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section className="coord-card" aria-labelledby="halls-title">
        <div className="page-section-head">
          <h2 id="halls-title" className="coord-card-title">
            Hall utilisation
          </h2>
          <button type="button" className="coord-button" onClick={() => onExport('utilisation')}>
            Export spreadsheet
          </button>
        </div>
        {utilisation.halls.length === 0 ? (
          <p className="coord-muted">No halls yet.</p>
        ) : (
          <div className="coord-table-wrapper">
            <table className="coord-table" aria-label="Hall utilisation">
              <thead>
                <tr>
                  <th scope="col">Hall</th>
                  <th scope="col">Building</th>
                  <th scope="col">Booked / open</th>
                  <th scope="col">Occupancy</th>
                  <th scope="col">Busiest week</th>
                </tr>
              </thead>
              <tbody>
                {[...utilisation.halls]
                  .sort((a, b) => (b.usedPercent ?? -1) - (a.usedPercent ?? -1))
                  .map((h) => {
                    const busiest = h.weeks.reduce<(typeof h.weeks)[number] | null>(
                      (best, w) => ((w.usedPercent ?? -1) > (best?.usedPercent ?? -1) ? w : best),
                      null,
                    )
                    return (
                      <tr key={h.hallId}>
                        <td>{h.hallName}</td>
                        <td>{h.buildingName}</td>
                        <td>
                          {hours(h.bookedHours)} / {hours(h.openHours)}
                        </td>
                        <td>{percent(h.usedPercent)}</td>
                        <td>
                          {busiest && busiest.usedPercent !== null
                            ? `${shortDate(busiest.weekStart)} (${busiest.usedPercent}%)`
                            : '—'}
                        </td>
                      </tr>
                    )
                  })}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section className="coord-card" aria-labelledby="more-title">
        <h2 id="more-title" className="coord-card-title page-section-head">
          Export and completeness reports
        </h2>
        <p className="coord-muted">
          Peak-hour occupancy and every timetable change (cancellations, reschedules and hall
          changes) are on <Link to="/reports/utilisation" className="coord-link">Utilisation &amp; Change Reports</Link>.
          Subjects still missing hours are on{' '}
          <Link to="/coordinator/unscheduled" className="coord-link">Unscheduled Subjects</Link>.
        </p>
        <div className="coord-actions" style={{ marginTop: 12 }}>
          <button type="button" className="coord-button" onClick={() => onExport('changes')}>
            Export changes spreadsheet
          </button>
        </div>
      </section>
    </>
  )
}
