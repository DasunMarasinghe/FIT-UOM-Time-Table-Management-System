import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { lecturerDisplayName, listDepartments, listLecturers } from '../../services/academicService'
import type { Department, Lecturer } from '../../services/academicService'
import { listWorkload } from '../../services/allocationService'
import type { LecturerWorkload } from '../../services/allocationService'
import { useSemesters } from '../reports/useSemesters'
import LecturerDialog from './LecturerDialog'
import SavedDialog from './SavedDialog'
import type { SavedResult } from './SavedDialog'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './AcademicPages.css'

type LoadStatus = LecturerWorkload['status']

/** How much more teaching a lecturer can take this semester (WorkloadService status). */
const loadLabels: Record<LoadStatus, string> = {
  OK: 'Can take more',
  NEAR: 'Near limit',
  OVER: 'Over limit',
}

interface Data {
  key: string
  departments: Department[]
  lecturers: Lecturer[]
  /** Lecturer id -> workload in the active semester; empty when there is no semester. */
  workload: Map<string, LecturerWorkload>
}

type DialogState = { lecturer?: Lecturer } | null

/**
 * Figma 14 "Lecturer Profiles". Weekly load and availability come from the workload service
 * for the active semester: "Near limit" and "Over limit" need the admin's review.
 */
export default function LecturersPage() {
  const { token } = useAuth()
  const { semesters, error: semestersError } = useSemesters(token)
  const [data, setData] = useState<Data | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [search, setSearch] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [status, setStatus] = useState<LoadStatus | ''>('')
  const [dialog, setDialog] = useState<DialogState>(null)
  const [saved, setSaved] = useState<SavedResult | null>(null)

  // Active semester first; null until the semesters have loaded.
  const semester = semesters === null ? null : (semesters[0] ?? undefined)
  const key = `${semester?.id ?? ''}|${reload}`

  useEffect(() => {
    if (!token || semester === null) return
    let cancelled = false
    Promise.all([
      listDepartments(token),
      listLecturers(token),
      semester ? listWorkload(token, semester.id) : Promise.resolve([]),
    ])
      .then(([departments, lecturers, workload]) => {
        if (cancelled) return
        setData({ key, departments, lecturers, workload: new Map(workload.map((w) => [w.lecturerId, w])) })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semester, key])

  const departmentName = useMemo(
    () => new Map((data?.departments ?? []).map((d) => [d.id, d.name])),
    [data],
  )

  const shown = useMemo(() => {
    if (!data) return null
    const text = search.trim().toLowerCase()
    return data.lecturers.filter(
      (l) =>
        (!text ||
          lecturerDisplayName(l).toLowerCase().includes(text) ||
          (l.email ?? '').toLowerCase().includes(text)) &&
        (!departmentId || l.departmentId === departmentId) &&
        (!status || data.workload.get(l.id)?.status === status),
    )
  }, [data, search, departmentId, status])

  const needReview = data ? [...data.workload.values()].filter((w) => w.status !== 'OK').length : 0

  function done(result: SavedResult) {
    setDialog(null)
    setSaved(result)
    setReload((n) => n + 1)
  }

  const shownPage = usePagedRows(shown, (row) => row.id)

  return (
    <>
      <PageHeader
        title="Lecturer Profiles"
        subtitle="Maintain departments, contact details, availability and teaching load"
      />

      <div className="page-body coord-page">
        {(error || semestersError) && (
          <p role="alert" className="coord-error">
            {error ?? semestersError}
          </p>
        )}

        {data && (
          <section aria-label="Summary" className="coord-stats coord-stats-3">
            <div className="coord-card">
              <p className="coord-stat-value">{data.lecturers.length}</p>
              <p className="coord-stat-label">Active lecturers</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{data.departments.length}</p>
              <p className="coord-stat-label">Departments</p>
            </div>
            <div className={`coord-card${needReview > 0 ? ' coord-stat-alert' : ''}`}>
              <p className="coord-stat-value">{needReview}</p>
              <p className="coord-stat-label">Teaching loads to review</p>
            </div>
          </section>
        )}

        <section className="coord-card" aria-labelledby="directory-title">
          <div className="coord-card-head">
            <h2 id="directory-title" className="coord-card-title">
              Lecturer directory
            </h2>
            <button
              type="button"
              className="coord-button-primary acad-add-button"
              disabled={!data}
              onClick={() => setDialog({})}
            >
              + Add Lecturer
            </button>
          </div>

          <div className="filter-row acad-filters">
            <input
              type="search"
              aria-label="Search lecturers"
              placeholder="Search lecturers"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <select aria-label="Department" value={departmentId} onChange={(e) => setDepartmentId(e.target.value)}>
              <option value="">All departments</option>
              {data?.departments.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name}
                </option>
              ))}
            </select>
            <select
              aria-label="Teaching load status"
              value={status}
              disabled={!semester}
              onChange={(e) => setStatus(e.target.value as LoadStatus | '')}
            >
              <option value="">All statuses</option>
              {(Object.keys(loadLabels) as LoadStatus[]).map((s) => (
                <option key={s} value={s}>
                  {loadLabels[s]}
                </option>
              ))}
            </select>
          </div>

          {!data && !error && <p role="status">Loading lecturers…</p>}
          {shown?.length === 0 && <p className="coord-muted">No lecturers match these filters.</p>}

          {shown && shown.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma acad-table" aria-label="Lecturer directory">
                <thead>
                  <tr>
                    <th scope="col">Lecturer</th>
                    <th scope="col">Department</th>
                    <th scope="col">Weekly load</th>
                    <th scope="col">Availability</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shownPage.rows.map((l) => {
                    const load = data!.workload.get(l.id)
                    return (
                      <tr key={l.id}>
                        <td>{lecturerDisplayName(l)}</td>
                        <td>{departmentName.get(l.departmentId) ?? l.departmentCode}</td>
                        <td>
                          {load ? `${load.plannedWeeklyHours} of ${load.maxWeeklyHours} hours` : `0 of ${l.maxWeeklyHours} hours`}
                        </td>
                        <td>
                          {!load || load.status === 'OK' ? (
                            loadLabels.OK
                          ) : (
                            <span className={`acad-review acad-review-${load.status.toLowerCase()}`}>
                              {loadLabels[load.status]}
                            </span>
                          )}
                        </td>
                        <td>
                          <button
                            type="button"
                            className="coord-link-button acad-row-action"
                            aria-label={`View profile ${lecturerDisplayName(l)}`}
                            onClick={() => setDialog({ lecturer: l })}
                          >
                            View profile
                          </button>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
              <Pagination label="Lecturer directory pages" {...shownPage.pagination} />
            </div>
          )}
        </section>

        <section className="coord-card" aria-labelledby="support-title">
          <h2 id="support-title" className="acad-related-title">
            Allocation support
          </h2>
          <p className="coord-muted acad-related-text">
            The coordinator can inspect each lecturer’s weekly availability and current load before
            assigning a subject and batch.
            {semester && ` Weekly load is for ${semester.academicYear} Semester ${semester.number}.`}
          </p>
        </section>
      </div>

      {dialog && token && data && (
        <LecturerDialog
          token={token}
          departments={data.departments}
          lecturer={dialog.lecturer}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
      {saved && <SavedDialog result={saved} onClose={() => setSaved(null)} />}
    </>
  )
}
