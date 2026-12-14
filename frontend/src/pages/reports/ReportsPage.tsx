import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  exportReport,
  fetchAllocationCount,
  fetchChanges,
  fetchUtilisation,
  fetchWorkload,
} from '../../services/reportsService'
import type {
  ChangeReport,
  ReportFormat,
  ReportName,
  UtilisationReport,
  Weekday,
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
  allocations: number
  unscheduled: number
}

const reportNames: Record<ReportName, string> = {
  workload: 'Lecturer workload',
  utilisation: 'Hall utilisation',
  changes: 'Timetable changes',
}

const dayNames: Record<Weekday, string> = {
  MONDAY: 'Monday',
  TUESDAY: 'Tuesday',
  WEDNESDAY: 'Wednesday',
  THURSDAY: 'Thursday',
  FRIDAY: 'Friday',
  SATURDAY: 'Saturday',
  SUNDAY: 'Sunday',
}

/** Screen 07: workload, hall utilisation and timetable completeness for a semester. */
export default function ReportsPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const { semesters, error: semestersError } = useSemesters(token)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<{ key: string; message: string } | null>(null)
  const [exportError, setExportError] = useState<string | null>(null)
  const [department, setDepartment] = useState('')
  const [report, setReport] = useState<ReportName>('workload')

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false

    Promise.all([
      fetchWorkload(token, semesterId),
      fetchUtilisation(token, { semesterId }),
      fetchChanges(token, { semesterId }),
      fetchAllocationCount(token, semesterId),
      listUnscheduled(token, semesterId),
    ])
      .then(([workload, utilisation, changes, allocations, unscheduled]) => {
        if (!cancelled)
          setData({ key: semesterId, workload, utilisation, changes, allocations, unscheduled: unscheduled.length })
      })
      .catch((e: Error) => {
        if (!cancelled) setError({ key: semesterId, message: e.message })
      })

    return () => {
      cancelled = true
    }
  }, [token, semesterId])

  async function download(format: ReportFormat = 'csv') {
    setExportError(null)
    try {
      await exportReport(token!, report, { semesterId }, format)
    } catch (e) {
      setExportError((e as Error).message)
    }
  }

  const failed = error?.key === semesterId ? error.message : null
  const ready = data?.key === semesterId ? data : null
  const departments = ready ? [...new Set(ready.workload.lecturers.map((l) => l.departmentCode))].sort() : []

  return (
    <>
      <PageHeader
        title="Reports"
        subtitle="Monitor workload, hall utilisation and timetable completeness"
      />

      <div className="page-body coord-page">
        <div className="page-top-link">
          <Link to={`/reports/utilisation${semesterId ? `?semesterId=${semesterId}` : ''}`} className="coord-link">
            Utilisation &amp; Changes →
          </Link>
        </div>

        {(semestersError || failed) && (
          <p role="alert" className="coord-error">
            {semestersError ?? failed}
          </p>
        )}
        {semesters?.length === 0 && <p className="coord-muted">There are no semesters yet.</p>}
        {semesterId && !ready && !failed && <p role="status">Loading reports…</p>}

        {ready && <Summary data={ready} />}

        <section className="coord-card filter-row" aria-label="Report filters">
          {semesters && semesters.length > 0 && (
            <SemesterPicker
              semesters={semesters}
              value={semesterId}
              onChange={(id) => setParams({ semesterId: id })}
            />
          )}
          <label className="coord-field">
            <span>Department</span>
            <select value={department} onChange={(e) => setDepartment(e.target.value)}>
              <option value="">All departments</option>
              {departments.map((d) => (
                <option key={d} value={d}>
                  {d}
                </option>
              ))}
            </select>
          </label>
          <label className="coord-field">
            <span>Report</span>
            <select value={report} onChange={(e) => setReport(e.target.value as ReportName)}>
              {(Object.keys(reportNames) as ReportName[]).map((r) => (
                <option key={r} value={r}>
                  {reportNames[r]}
                </option>
              ))}
            </select>
          </label>
        </section>

        {ready && (
          <>
            <p className="coord-muted">
              {ready.workload.period.semesterName}: {shortDate(ready.workload.period.from)} –{' '}
              {shortDate(ready.workload.period.to)}
            </p>
            <div className="page-grid-2">
              <Workload data={ready} department={department} />
              <Halls data={ready} />
            </div>
          </>
        )}

        {exportError && (
          <p role="alert" className="coord-error">
            {exportError}
          </p>
        )}

        <section className="coord-card export-card" aria-labelledby="export-title">
          <div>
            <h2 id="export-title" className="coord-card-title">
              Export and completeness reports
            </h2>
            <p className="coord-muted">
              Download the chosen report ({reportNames[report].toLowerCase()}) as a spreadsheet. Peak
              hours and every change are on{' '}
              <Link to="/reports/utilisation" className="coord-link">
                Utilisation &amp; Change Reports
              </Link>
              ; subjects still missing hours are on{' '}
              <Link to="/coordinator/unscheduled" className="coord-link">
                Unscheduled Subjects
              </Link>
              .
            </p>
          </div>
          <button type="button" className="coord-button" onClick={() => void download()} disabled={!semesterId}>
            Export spreadsheet
          </button>
          <button type="button" className="coord-button" onClick={() => void download('pdf')} disabled={!semesterId}>
            Export PDF
          </button>
        </section>
      </div>
    </>
  )
}

function Summary({ data }: { data: Data }) {
  const { totals } = data.changes
  const stats = [
    { label: 'Teaching allocations', value: String(data.allocations) },
    { label: 'Unscheduled subjects', value: String(data.unscheduled), alert: data.unscheduled > 0 },
    { label: 'Hall occupancy', value: percent(data.utilisation.usedPercent) },
    { label: 'Session changes', value: String(totals.cancellations + totals.reschedules + totals.relocations) },
  ]

  return (
    <section aria-label="Summary" className="coord-stats">
      {stats.map((s) => (
        <article key={s.label} className={`coord-card${s.alert ? ' coord-stat-alert' : ''}`}>
          <p className="coord-stat-value">{s.value}</p>
          <p className="coord-stat-label">{s.label}</p>
        </article>
      ))}
    </section>
  )
}

function Workload({ data, department }: { data: Data; department: string }) {
  const lecturers = data.workload.lecturers
    .filter((l) => !department || l.departmentCode === department)
    .sort((a, b) => b.loadPercent - a.loadPercent)

  return (
    <section className="coord-card" aria-labelledby="workload-title">
      <h2 id="workload-title" className="coord-card-title page-section-head">
        Lecturer workload
      </h2>
      {lecturers.length === 0 ? (
        <p className="coord-muted">No lecturers{department ? ' in this department' : ''}.</p>
      ) : (
        <ul className="bar-list" aria-label="Weekly hours against each lecturer's maximum">
          {lecturers.map((l) => (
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
                  <span
                    className={`coord-badge ${l.status === 'OVER' ? 'coord-badge-blocking' : 'coord-badge-warning'}`}
                    style={{ marginLeft: 6 }}
                  >
                    {l.status === 'OVER' ? 'Over' : 'Near'}
                  </span>
                )}
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

function Halls({ data }: { data: Data }) {
  const halls = [...data.utilisation.halls].sort((a, b) => (b.usedPercent ?? -1) - (a.usedPercent ?? -1))

  return (
    <section className="coord-card" aria-labelledby="halls-title">
      <h2 id="halls-title" className="coord-card-title page-section-head">
        Hall utilisation
      </h2>
      {halls.length === 0 ? (
        <p className="coord-muted">No halls yet.</p>
      ) : (
        <div className="coord-table-wrapper">
          <table className="coord-table" aria-label="Hall utilisation">
            <thead>
              <tr>
                <th scope="col">Hall</th>
                <th scope="col">Occupancy</th>
                <th scope="col">Peak day</th>
              </tr>
            </thead>
            <tbody>
              {halls.map((h) => (
                <tr key={h.hallId}>
                  <td>
                    {h.hallName}
                    <br />
                    <span className="coord-muted">{h.buildingName}</span>
                  </td>
                  <td title={`${hours(h.bookedHours)} booked of ${hours(h.openHours)} open`}>
                    {percent(h.usedPercent)}
                  </td>
                  <td>{h.peakDay ? <span className="peak-day">{dayNames[h.peakDay]}</span> : '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
