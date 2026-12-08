import { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { listSemesters, listUnscheduled } from '../../services/timetableService'
import type { Semester, UnscheduledOffering } from '../../services/timetableService'
import SemesterPicker from './SemesterPicker'
import './CoordinatorPages.css'

export default function UnscheduledPage() {
  const { token } = useAuth()
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [rows, setRows] = useState<{ key: string; items: UnscheduledOffering[] } | null>(null)
  const [error, setError] = useState<string | null>(null)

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
    listUnscheduled(token, semesterId)
      .then((items) => {
        if (!cancelled) setRows({ key: semesterId, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId])

  const loading = !rows || rows.key !== semesterId
  const items = rows?.items ?? []

  function schedule(o: UnscheduledOffering) {
    const query = new URLSearchParams({
      semesterId: o.semesterId,
      batchId: o.batchId,
      offeringId: o.offeringId,
    })
    navigate(`/coordinator/timetable?${query}`)
  }

  return (
    <>
      <PageHeader
        title="Unscheduled Subjects"
        subtitle="Subjects whose weekly hours are not all in the timetable"
      />

      <div className="page-body coord-page">
        {semesters !== null && (
          <div className="coord-toolbar">
            <SemesterPicker
              semesters={semesters}
              value={semesterId}
              onChange={(id) => setParams({ semesterId: id })}
            />
          </div>
        )}

        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        {semesterId && loading && !error && <p role="status">Loading subjects…</p>}

        {!loading && items.length === 0 && (
          <section className="coord-card">
            <p className="coord-muted">Every subject in this semester is fully scheduled.</p>
          </section>
        )}

        {!loading && items.length > 0 && (
          <section className="coord-card coord-table-wrapper">
            <table className="coord-table" aria-label="Unscheduled subjects">
              <thead>
                <tr>
                  <th scope="col">Subject</th>
                  <th scope="col">Batch</th>
                  <th scope="col">Status</th>
                  <th scope="col">Hours planned</th>
                  <th scope="col">Hours missing</th>
                  <th scope="col">
                    <span className="visually-hidden">Action</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {items.map((o) => (
                  <tr key={o.offeringId}>
                    <td>
                      {o.subjectCode} · {o.subjectName}
                    </td>
                    <td>{o.batchName}</td>
                    <td>
                      <span
                        className={`coord-badge${o.status === 'NOT_SCHEDULED' ? ' coord-badge-blocking' : ' coord-badge-warning'}`}
                      >
                        {o.status === 'NOT_SCHEDULED' ? 'Not scheduled' : 'Partly scheduled'}
                      </span>
                    </td>
                    <td>
                      {o.plannedHours} of {o.requiredHours}
                    </td>
                    <td>{o.missingHours}</td>
                    <td>
                      <button type="button" className="coord-button" onClick={() => schedule(o)}>
                        Schedule
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}
      </div>
    </>
  )
}
