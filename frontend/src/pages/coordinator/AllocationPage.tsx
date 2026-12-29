import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { listAllocations, listWorkload } from '../../services/allocationService'
import type { Allocation, LecturerWorkload } from '../../services/allocationService'
import { listOfferings } from '../../services/timetableService'
import type { Offering } from '../../services/timetableService'
import { useSemesters } from '../reports/useSemesters'
import AllocationDialog from './AllocationDialog'
import SemesterPicker from './SemesterPicker'
import './CoordinatorPages.css'
import '../common/SharedPages.css'

interface Data {
  key: string
  offerings: Offering[]
  allocations: Allocation[]
  workload: LecturerWorkload[]
}

/** One table row: an allocation, or a subject nobody teaches yet. */
type Row =
  | { kind: 'assigned'; offering: Offering; allocation: Allocation }
  | { kind: 'unallocated'; offering: Offering }

type DialogState = { allocation?: Allocation; offeringId?: string } | null

type StatusFilter = '' | 'assigned' | 'unallocated'

/** Screen 04: who teaches each subject this semester, and how loaded each lecturer is. */
export default function AllocationPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const { semesters, error: semestersError } = useSemesters(token)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [batchId, setBatchId] = useState('')
  const [status, setStatus] = useState<StatusFilter>('')
  const [dialog, setDialog] = useState<DialogState>(null)
  const [message, setMessage] = useState<string | null>(null)

  const semesterId = params.get('semesterId') || semesters?.[0]?.id || ''
  const semester = semesters?.find((s) => s.id === semesterId)
  const key = `${semesterId}|${reload}`

  useEffect(() => {
    if (!token || !semesterId) return
    let cancelled = false
    Promise.all([
      listOfferings(token, semesterId),
      listAllocations(token, { semesterId }),
      listWorkload(token, semesterId),
    ])
      .then(([offerings, allocations, workload]) => {
        if (!cancelled) setData({ key, offerings, allocations, workload })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId, key])

  const ready = data?.key === key ? data : null

  const rows = useMemo(() => {
    if (!ready) return []
    const byOffering = new Map<string, Allocation[]>()
    for (const a of ready.allocations) {
      byOffering.set(a.offeringId, [...(byOffering.get(a.offeringId) ?? []), a])
    }
    return [...ready.offerings]
      .sort((a, b) => a.subjectCode.localeCompare(b.subjectCode) || a.batchName.localeCompare(b.batchName))
      .flatMap((offering): Row[] => {
        const allocations = byOffering.get(offering.id) ?? []
        return allocations.length === 0
          ? [{ kind: 'unallocated', offering }]
          : allocations
              .sort((a, b) => a.role.localeCompare(b.role) || a.lecturerName.localeCompare(b.lecturerName))
              .map((allocation) => ({ kind: 'assigned', offering, allocation }))
      })
  }, [ready])

  const batches = useMemo(() => {
    const seen = new Map((ready?.offerings ?? []).map((o) => [o.batchId, o.batchName]))
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name))
  }, [ready])

  const shown = rows.filter(
    (r) =>
      (!batchId || r.offering.batchId === batchId) &&
      (!status || (status === 'assigned') === (r.kind === 'assigned')),
  )
  const unallocated = rows.filter((r) => r.kind === 'unallocated').length
  const teaching = new Set(ready?.allocations.map((a) => a.lecturerId)).size
  const loaded = (ready?.workload ?? []).filter((w) => w.plannedWeeklyHours > 0)

  function chooseSemester(id: string) {
    setParams({ semesterId: id })
    setBatchId('')
    setMessage(null)
  }

  // "Allocate lecturer" on Unallocated Sessions opens the dialog for one subject.
  const preselected = params.get('offeringId')
  const openDialog: DialogState =
    dialog ?? (preselected && ready?.offerings.some((o) => o.id === preselected) ? { offeringId: preselected } : null)

  function closeDialog() {
    setDialog(null)
    if (preselected) {
      const next = new URLSearchParams(params)
      next.delete('offeringId')
      setParams(next)
    }
  }

  function done(text: string) {
    closeDialog()
    setMessage(text)
    setReload((n) => n + 1)
  }

  const shownPage = usePagedRows(shown, (row) => row.kind === 'assigned' ? row.allocation.id : row.offering.id)

  return (
    <>
      <PageHeader
        title="Lecturer Allocation Management"
        subtitle={
          semester
            ? `Faculty of Information Technology · Academic Year ${semester.academicYear} · Semester ${semester.number}`
            : 'Faculty of Information Technology'
        }
      />

      <div className="page-body coord-page">
        {(error || semestersError) && (
          <p role="alert" className="coord-error">
            {error ?? semestersError}
          </p>
        )}
        {semesters?.length === 0 && <p className="coord-muted">There are no semesters yet.</p>}
        {semesterId && !ready && !error && <p role="status">Loading allocations…</p>}

        {ready && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            <div className="coord-card">
              <p className="coord-stat-value">{ready.allocations.length}</p>
              <p className="coord-stat-label">Total allocations</p>
            </div>
            <div className={`coord-card${unallocated > 0 ? ' coord-stat-alert' : ''}`}>
              <p className="coord-stat-value">{unallocated}</p>
              <p className="coord-stat-label">Unallocated subjects</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{teaching}</p>
              <p className="coord-stat-label">Lecturers teaching</p>
            </div>
          </section>
        )}

        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        <section className="coord-card" aria-labelledby="allocations-title">
          <div className="coord-card-head">
            <h2 id="allocations-title" className="coord-card-title">
              Teaching Allocations
            </h2>
            {ready && semester?.status !== 'CLOSED' && (
              <button
                type="button"
                className="coord-link-button coord-link-large"
                onClick={() => {
                  setMessage(null)
                  setDialog({})
                }}
              >
                + Allocate Lecturer
              </button>
            )}
          </div>

          <div className="filter-row coord-filters">
            {semesters && semesters.length > 0 && (
              <SemesterPicker semesters={semesters} value={semesterId} onChange={chooseSemester} />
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
              <span>Allocation status</span>
              <select value={status} onChange={(e) => setStatus(e.target.value as StatusFilter)}>
                <option value="">All statuses</option>
                <option value="assigned">Assigned</option>
                <option value="unallocated">Unallocated</option>
              </select>
            </label>
          </div>

          {ready && shown.length === 0 && (
            <p className="coord-muted">No subjects match these filters.</p>
          )}

          {ready && shown.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="Teaching allocations">
                <thead>
                  <tr>
                    <th scope="col">Subject</th>
                    <th scope="col">Batch</th>
                    <th scope="col">Assigned lecturer</th>
                    <th scope="col">Weekly load</th>
                    <th scope="col">Status</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shownPage.rows.map((row) => {
                    const o = row.offering
                    const subject = `${o.subjectCode} — ${o.subjectName}`
                    return row.kind === 'assigned' ? (
                      <tr key={row.allocation.id}>
                        <td>{subject}</td>
                        <td>{o.batchName}</td>
                        <td>
                          {row.allocation.lecturerName}
                          {row.allocation.role === 'ASSISTANT' && (
                            <span className="coord-muted"> (assistant)</span>
                          )}
                        </td>
                        <td>{row.allocation.weeklyHours} hrs</td>
                        <td>
                          <span className="coord-badge coord-badge-ok">Assigned</span>
                        </td>
                        <td>
                          {semester?.status !== 'CLOSED' && (
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Edit ${o.subjectCode} ${row.allocation.lecturerName}`}
                              onClick={() => {
                                setMessage(null)
                                setDialog({ allocation: row.allocation })
                              }}
                            >
                              Edit
                            </button>
                          )}
                        </td>
                      </tr>
                    ) : (
                      <tr key={o.id}>
                        <td>{subject}</td>
                        <td>{o.batchName}</td>
                        <td className="coord-muted">Unassigned</td>
                        <td>—</td>
                        <td>
                          <span className="coord-badge coord-badge-warning">Unallocated</span>
                        </td>
                        <td>
                          {semester?.status !== 'CLOSED' && (
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Assign ${o.subjectCode} ${o.batchName}`}
                              onClick={() => {
                                setMessage(null)
                                setDialog({ offeringId: o.id })
                              }}
                            >
                              Assign
                            </button>
                          )}
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
              <Pagination label="Allocation pages" {...shownPage.pagination} />
            </div>
          )}
        </section>

        {ready && (
          <section className="coord-card" aria-labelledby="workload-title">
            <div className="coord-card-head">
              <h2 id="workload-title" className="coord-card-title">
                Lecturer Workload Overview
              </h2>
              <Link className="coord-link" to={`/coordinator/workload?semesterId=${encodeURIComponent(semesterId)}`}>
                Workload balance →
              </Link>
            </div>
            {loaded.length === 0 ? (
              <p className="coord-muted">No lecturer has teaching hours yet.</p>
            ) : (
              <ul className="bar-list" aria-label="Weekly hours against each lecturer's maximum">
                {loaded.map((l) => (
                  <li key={l.lecturerId} className="bar-row">
                    <span>{l.lecturerName}</span>
                    <span className="bar-track" aria-hidden="true">
                      <span
                        className={`bar-fill${l.status === 'OVER' ? ' bar-fill-over' : l.status === 'NEAR' ? ' bar-fill-near' : ''}`}
                        style={{ width: `${Math.min(l.loadPercent, 100)}%`, display: 'block' }}
                      />
                    </span>
                    <span className="bar-value">
                      {l.plannedWeeklyHours}/{l.maxWeeklyHours} hours
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}
      </div>

      {openDialog && token && ready && (
        <AllocationDialog
          token={token}
          semesterId={semesterId}
          offerings={ready.offerings}
          allocation={openDialog.allocation}
          offeringId={openDialog.offeringId}
          onDone={done}
          onClose={closeDialog}
        />
      )}
    </>
  )
}
