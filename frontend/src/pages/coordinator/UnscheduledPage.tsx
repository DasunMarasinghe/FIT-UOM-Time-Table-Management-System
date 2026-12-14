import { useEffect, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { listAllocations } from '../../services/allocationService'
import type { Allocation } from '../../services/allocationService'
import { listOfferings, listSemesters, listUnscheduled } from '../../services/timetableService'
import type { Offering, Semester, UnscheduledOffering } from '../../services/timetableService'
import SemesterPicker from './SemesterPicker'
import './CoordinatorPages.css'

interface Data {
  key: string
  offerings: Offering[]
  unscheduled: UnscheduledOffering[]
  allocations: Allocation[]
}

/** A subject of the semester that still needs a lecturer, timetable hours, or both. */
interface Row {
  offering: Offering
  lecturers: string[]
  /** Set when some of its weekly hours are not in the timetable. */
  hours: UnscheduledOffering | null
}

type Missing = '' | 'lecturer' | 'hours' | 'both'

const missingLabels: Record<Exclude<Missing, ''>, string> = {
  lecturer: 'Lecturer',
  hours: 'Timetable hours',
  both: 'Both',
}

const needsLecturer = (r: Row) => r.lecturers.length === 0

/** Figma 08 "Unallocated Sessions": what is still missing before the timetable is published. */
export default function UnscheduledPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [batchId, setBatchId] = useState('')
  const [missing, setMissing] = useState<Missing>('')

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listSemesters(token)
      .then((found) => {
        if (!cancelled) setSemesters(found)
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token])

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false
    Promise.all([
      listOfferings(token, semesterId),
      listUnscheduled(token, semesterId),
      listAllocations(token, { semesterId }),
    ])
      .then(([offerings, unscheduled, allocations]) => {
        if (!cancelled) setData({ key: semesterId, offerings, unscheduled, allocations })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId])

  const ready = data?.key === semesterId ? data : null

  const rows = useMemo(() => {
    if (!ready) return []
    const hoursById = new Map(ready.unscheduled.map((u) => [u.offeringId, u]))
    const lecturersById = new Map<string, string[]>()
    for (const a of ready.allocations) {
      lecturersById.set(a.offeringId, [...(lecturersById.get(a.offeringId) ?? []), a.lecturerName])
    }
    return ready.offerings
      .map((offering): Row => ({
        offering,
        lecturers: (lecturersById.get(offering.id) ?? []).sort(),
        hours: hoursById.get(offering.id) ?? null,
      }))
      .filter((r) => needsLecturer(r) || r.hours)
      .sort(
        (a, b) =>
          a.offering.batchName.localeCompare(b.offering.batchName) ||
          a.offering.subjectCode.localeCompare(b.offering.subjectCode),
      )
  }, [ready])

  const batches = useMemo(() => {
    const seen = new Map(rows.map((r) => [r.offering.batchId, r.offering.batchName]))
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name))
  }, [rows])

  const shown = rows.filter(
    (r) =>
      (!batchId || r.offering.batchId === batchId) &&
      (missing === '' ||
        (missing === 'lecturer' && needsLecturer(r)) ||
        (missing === 'hours' && r.hours !== null) ||
        (missing === 'both' && needsLecturer(r) && r.hours !== null)),
  )

  const missingLecturers = rows.filter(needsLecturer).length
  const missingHours = rows.filter((r) => r.hours).length
  const missingBoth = rows.filter((r) => needsLecturer(r) && r.hours).length

  return (
    <>
      <PageHeader
        title="Unallocated Sessions"
        subtitle="Find missing lecturers and timetable hours before publishing the semester timetable"
      />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        {semesterId && !ready && !error && <p role="status">Loading subjects…</p>}

        {ready && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            <div className="coord-card">
              <p className={`coord-stat-value${missingLecturers > 0 ? ' coord-stat-value-warning' : ''}`}>
                {missingLecturers}
              </p>
              <p className="coord-stat-label">Missing lecturers</p>
            </div>
            <div className="coord-card">
              <p className={`coord-stat-value${missingHours > 0 ? ' coord-stat-value-warning' : ''}`}>
                {missingHours}
              </p>
              <p className="coord-stat-label">Missing timetable hours</p>
            </div>
            <div className={`coord-card${missingBoth > 0 ? ' coord-stat-alert' : ''}`}>
              <p className="coord-stat-value">{missingBoth}</p>
              <p className="coord-stat-label">Missing both</p>
            </div>
          </section>
        )}

        <section className="coord-card" aria-labelledby="unallocated-title">
          <h2 id="unallocated-title" className="coord-card-title">
            Sessions requiring allocation
          </h2>

          <div className="filter-row coord-filters">
            {semesters !== null && (
              <SemesterPicker
                semesters={semesters}
                value={semesterId}
                onChange={(id) => {
                  setParams({ semesterId: id })
                  setBatchId('')
                }}
              />
            )}
            <label className="coord-field">
              <span>Batch</span>
              <select value={batchId} onChange={(e) => setBatchId(e.target.value)}>
                <option value="">All batches</option>
                {batches.map((b) => (
                  <option key={b.id} value={b.id}>
                    {b.name}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>Missing</span>
              <select value={missing} onChange={(e) => setMissing(e.target.value as Missing)}>
                <option value="">Any resource</option>
                {(Object.keys(missingLabels) as Exclude<Missing, ''>[]).map((m) => (
                  <option key={m} value={m}>
                    {missingLabels[m]}
                  </option>
                ))}
              </select>
            </label>
          </div>

          {ready && rows.length === 0 && (
            <p className="coord-muted">
              Every subject in this semester has a lecturer and all its weekly hours in the timetable.
            </p>
          )}
          {ready && rows.length > 0 && shown.length === 0 && (
            <p className="coord-muted">No subjects match these filters.</p>
          )}

          {ready && shown.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="Sessions requiring allocation">
                <thead>
                  <tr>
                    <th scope="col">Subject / Batch</th>
                    <th scope="col">Hours</th>
                    <th scope="col">Lecturer</th>
                    <th scope="col">Timetable</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shown.map((r) => (
                    <UnallocatedRow key={r.offering.id} row={r} />
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <section className="coord-card" aria-labelledby="readiness-title">
          <h2 id="readiness-title" className="coord-card-title">
            Publication readiness
          </h2>
          <p className="coord-muted">
            Give every subject a lecturer and put all its weekly hours in the timetable before it is
            published.
          </p>
        </section>
      </div>
    </>
  )
}

function UnallocatedRow({ row: { offering: o, lecturers, hours } }: { row: Row }) {
  const noLecturer = lecturers.length === 0
  const allocate = `/coordinator/allocations?${new URLSearchParams({ semesterId: o.semesterId, offeringId: o.id })}`
  const schedule = `/coordinator/timetable?${new URLSearchParams({
    semesterId: o.semesterId,
    batchId: o.batchId,
    offeringId: o.id,
  })}`
  // A subject needs a lecturer before it can be timetabled, so that comes first.
  const action = noLecturer
    ? { text: hours ? 'Resolve allocation' : 'Allocate lecturer', to: allocate }
    : { text: 'Schedule', to: schedule }

  return (
    <tr>
      <td>
        {o.subjectCode} · {o.batchName}
        <br />
        <span className="coord-muted">{o.subjectName}</span>
      </td>
      <td>{hours ? `${hours.plannedHours} of ${hours.requiredHours} hours planned` : 'All hours planned'}</td>
      <td>
        {noLecturer ? <span className="coord-badge coord-badge-unallocated">Unallocated</span> : lecturers.join(', ')}
      </td>
      <td>
        {!hours ? (
          <span className="coord-badge coord-badge-ok">Scheduled</span>
        ) : hours.status === 'NOT_SCHEDULED' ? (
          <span className="coord-badge coord-badge-unallocated">Not scheduled</span>
        ) : (
          <span className="coord-badge coord-badge-warning">Partly scheduled</span>
        )}
      </td>
      <td>
        <Link className="coord-link" to={action.to} aria-label={`${action.text}: ${o.subjectCode} ${o.batchName}`}>
          {action.text}
        </Link>
      </td>
    </tr>
  )
}
