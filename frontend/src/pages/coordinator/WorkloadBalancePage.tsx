import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  getLecturerAvailability,
  listAllocations,
  listDepartments,
  listWorkload,
} from '../../services/allocationService'
import type {
  Allocation,
  Department,
  LecturerAvailability,
  LecturerWorkload,
} from '../../services/allocationService'
import { listOfferings } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import AvailabilityTable from '../lecturer/AvailabilityTable'
import { hours, useSemesters } from '../reports/useSemesters'
import SemesterPicker from './SemesterPicker'
import './CoordinatorPages.css'
import '../common/SharedPages.css'

interface Data {
  key: string
  workload: LecturerWorkload[]
  allocations: Allocation[]
  unallocated: number
}

type Sort = 'hours' | 'load' | 'name'

const sorts: Record<Sort, string> = {
  hours: 'Weekly hours',
  load: 'Load against maximum',
  name: 'Name',
}

/** Shown in the "View availability" dialog. */
type AvailabilityView =
  | { lecturer: LecturerWorkload; status: 'loading' }
  | { lecturer: LecturerWorkload; status: 'ready'; availability: LecturerAvailability }
  | { lecturer: LecturerWorkload; status: 'error'; message: string }

/** Screen 38: compare teaching loads across the department before allocating lecturers. */
export default function WorkloadBalancePage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const { semesters, error: semestersError } = useSemesters(token)
  const [departments, setDepartments] = useState<Department[]>([])
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [sort, setSort] = useState<Sort>('hours')
  const [view, setView] = useState<AvailabilityView | null>(null)

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''
  const departmentId = params.get('departmentId') ?? ''
  const key = `${semesterId}|${departmentId}`

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listDepartments(token)
      .then((found) => {
        if (!cancelled) setDepartments([...found].sort((a, b) => a.name.localeCompare(b.name)))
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
      listWorkload(token, semesterId, departmentId || undefined),
      listAllocations(token, { semesterId }),
      listOfferings(token, semesterId),
    ])
      .then(([workload, allocations, offerings]) => {
        if (cancelled) return
        const allocated = new Set(allocations.map((a) => a.offeringId))
        const unallocated = offerings.filter((o) => !allocated.has(o.id)).length
        setData({ key, workload, allocations, unallocated })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId, departmentId, key])

  const ready = data?.key === key ? data : null
  const departmentName = new Map(departments.map((d) => [d.code, d.name]))
  const subjects = new Map<string, number>()
  for (const a of ready?.allocations ?? []) subjects.set(a.lecturerId, (subjects.get(a.lecturerId) ?? 0) + 1)

  const lecturers = [...(ready?.workload ?? [])].sort((a, b) =>
    sort === 'name'
      ? a.lecturerName.localeCompare(b.lecturerName)
      : sort === 'load'
        ? b.loadPercent - a.loadPercent || a.lecturerName.localeCompare(b.lecturerName)
        : b.plannedWeeklyHours - a.plannedWeeklyHours || a.lecturerName.localeCompare(b.lecturerName),
  )
  const teaching = lecturers.filter((l) => l.plannedWeeklyHours > 0)
  const average =
    teaching.length === 0 ? 0 : teaching.reduce((sum, l) => sum + l.plannedWeeklyHours, 0) / teaching.length

  function choose(changes: Record<string, string>) {
    const next = new URLSearchParams(params)
    for (const [name, value] of Object.entries(changes)) {
      if (value) next.set(name, value)
      else next.delete(name)
    }
    setParams(next)
  }

  function showAvailability(lecturer: LecturerWorkload) {
    if (!token) return
    setView({ lecturer, status: 'loading' })
    getLecturerAvailability(token, lecturer.lecturerId)
      .then((availability) => setView({ lecturer, status: 'ready', availability }))
      .catch((e: Error) => setView({ lecturer, status: 'error', message: e.message }))
  }

  return (
    <>
      <PageHeader
        title="Workload Balance"
        subtitle="Compare teaching loads across the department before allocating lecturers"
      />

      <div className="page-body coord-page">
        {(error || semestersError) && (
          <p role="alert" className="coord-error">
            {error ?? semestersError}
          </p>
        )}
        {semesters?.length === 0 && <p className="coord-muted">There are no semesters yet.</p>}
        {semesterId && !ready && !error && <p role="status">Loading workload…</p>}

        {ready && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            <div className="coord-card">
              <p className="coord-stat-value">{teaching.length}</p>
              <p className="coord-stat-label">Active lecturers</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{hours(Math.round(average * 10) / 10)}</p>
              <p className="coord-stat-label">Average weekly load</p>
            </div>
            <div className={`coord-card${ready.unallocated > 0 ? ' coord-stat-alert' : ''}`}>
              <p className="coord-stat-value">{ready.unallocated}</p>
              <p className="coord-stat-label">Unallocated subjects</p>
            </div>
          </section>
        )}

        <section className="coord-card" aria-labelledby="balance-title">
          <h2 id="balance-title" className="coord-card-title coord-card-head">
            Department teaching workload
          </h2>

          <div className="filter-row coord-filters">
            <label className="coord-field">
              <span>Department</span>
              <select value={departmentId} onChange={(e) => choose({ departmentId: e.target.value })}>
                <option value="">All departments</option>
                {departments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </label>
            {semesters && semesters.length > 0 && (
              <SemesterPicker
                semesters={semesters}
                value={semesterId}
                onChange={(id) => choose({ semesterId: id })}
              />
            )}
            <label className="coord-field">
              <span>Sort</span>
              <select value={sort} onChange={(e) => setSort(e.target.value as Sort)}>
                {(Object.keys(sorts) as Sort[]).map((s) => (
                  <option key={s} value={s}>
                    Sort: {sorts[s]}
                  </option>
                ))}
              </select>
            </label>
          </div>

          {ready && lecturers.length === 0 && <p className="coord-muted">No lecturers match these filters.</p>}

          {ready && lecturers.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="Lecturer workload">
                <thead>
                  <tr>
                    <th scope="col">Lecturer</th>
                    <th scope="col">Department</th>
                    <th scope="col">Subjects</th>
                    <th scope="col">Weekly hours</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {lecturers.map((l) => (
                    <tr key={l.lecturerId}>
                      <td>{l.lecturerName}</td>
                      <td>{departmentName.get(l.departmentCode) ?? l.departmentCode}</td>
                      <td>{subjects.get(l.lecturerId) ?? 0}</td>
                      <td>
                        {hours(l.plannedWeeklyHours)}{' '}
                        <span className="coord-muted">of {l.maxWeeklyHours} h</span>
                        {l.status !== 'OK' && (
                          <span
                            className={`coord-badge ${l.status === 'OVER' ? 'coord-badge-blocking' : 'coord-badge-warning'}`}
                            style={{ marginLeft: 6 }}
                          >
                            {l.status === 'OVER' ? 'Over limit' : 'Near limit'}
                          </span>
                        )}
                      </td>
                      <td>
                        <button
                          type="button"
                          className="coord-link-button"
                          aria-label={`View availability of ${l.lecturerName}`}
                          onClick={() => showAvailability(l)}
                        >
                          View availability
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <section className="coord-card" aria-labelledby="decision-title">
          <h2 id="decision-title" className="coord-card-title">
            Allocation decision support
          </h2>
          <p className="coord-muted">
            Use workload and weekly availability together. A lecturer is marked near their limit
            from 90% of their maximum weekly hours, and over it above the maximum.
          </p>
        </section>
      </div>

      {view && (
        <Dialog
          title="Lecturer availability"
          description="Read-only availability preview for workload planning."
          onClose={() => setView(null)}
        >
          <div className="coord-dialog-body">
            <p>
              {view.lecturer.lecturerName} · Monday–Friday · {hours(view.lecturer.plannedWeeklyHours)} a
              week planned
            </p>
            {view.status === 'loading' && <p role="status">Loading availability…</p>}
            {view.status === 'error' && (
              <p role="alert" className="coord-error">
                {view.message}
              </p>
            )}
            {view.status === 'ready' && (
              <AvailabilityTable
                windows={view.availability.windows}
                label={`Availability of ${view.lecturer.lecturerName}`}
              />
            )}
            <div className="coord-dialog-buttons">
              <button type="button" className="coord-button" onClick={() => setView(null)}>
                Close
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </>
  )
}
