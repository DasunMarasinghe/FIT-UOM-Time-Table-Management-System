import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { listDepartments, listProgrammes } from '../../services/academicService'
import type { Department, Programme, ProgrammeStatus } from '../../services/academicService'
import ProgrammeDialog from './ProgrammeDialog'
import SavedDialog from './SavedDialog'
import type { SavedResult } from './SavedDialog'

type DialogState = { programme?: Programme } | null

/** Figma 35 "Degree Programmes": search, department and status filters, add and edit. */
export default function ProgrammesTab({ token }: { token: string }) {
  const [departments, setDepartments] = useState<Department[]>([])
  const [search, setSearch] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [status, setStatus] = useState<ProgrammeStatus | ''>('')
  const [programmes, setProgrammes] = useState<Programme[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState<DialogState>(null)
  const [saved, setSaved] = useState<SavedResult | null>(null)

  useEffect(() => {
    let cancelled = false
    listDepartments(token)
      .then((found) => {
        if (!cancelled) setDepartments(found)
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token])

  useEffect(() => {
    let cancelled = false
    // Wait a moment while the admin is typing in the search box.
    const timer = setTimeout(() => {
      listProgrammes(token, { search, departmentId, status })
        .then((found) => {
          if (!cancelled) setProgrammes(found)
        })
        .catch((e: Error) => {
          if (!cancelled) setError(e.message)
        })
    }, 250)
    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [token, search, departmentId, status, reload])

  const departmentName = useMemo(() => new Map(departments.map((d) => [d.id, d.name])), [departments])

  function done(result: SavedResult) {
    setDialog(null)
    setSaved(result)
    setReload((n) => n + 1)
  }

  const programmesPage = usePagedRows(programmes, (row) => row.id)

  return (
    <section className="coord-card" aria-labelledby="programmes-title">
      <div className="coord-card-head">
        <h2 id="programmes-title" className="coord-card-title">
          Degree programmes
        </h2>
        <button
          type="button"
          className="coord-button-primary acad-add-button acad-add-button-wide"
          onClick={() => setDialog({})}
        >
          + Add Programme
        </button>
      </div>

      {error && (
        <p role="alert" className="coord-error">
          {error}
        </p>
      )}

      <div className="filter-row acad-filters">
        <input
          type="search"
          aria-label="Search programmes"
          placeholder="Search programmes"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        <select aria-label="Department" value={departmentId} onChange={(e) => setDepartmentId(e.target.value)}>
          <option value="">All departments</option>
          {departments.map((d) => (
            <option key={d.id} value={d.id}>
              {d.name}
            </option>
          ))}
        </select>
        <select
          aria-label="Status"
          value={status}
          onChange={(e) => setStatus(e.target.value as ProgrammeStatus | '')}
        >
          <option value="">All statuses</option>
          <option value="ACTIVE">Active</option>
          <option value="INACTIVE">Inactive</option>
        </select>
      </div>

      {!programmes && !error && <p role="status">Loading degree programmes…</p>}
      {programmes?.length === 0 && <p className="coord-muted">No programmes match these filters.</p>}

      {programmes && programmes.length > 0 && (
        <div className="coord-table-wrapper">
          <table className="coord-table coord-table-figma acad-table" aria-label="Degree programmes">
            <colgroup>
              <col style={{ width: '9%' }} />
              <col style={{ width: '40%' }} />
              <col style={{ width: '21%' }} />
              <col style={{ width: '14%' }} />
              <col style={{ width: '16%' }} />
            </colgroup>
            <thead>
              <tr>
                <th scope="col">Code</th>
                <th scope="col">Programme</th>
                <th scope="col">Department</th>
                <th scope="col">Status</th>
                <th scope="col">Action</th>
              </tr>
            </thead>
            <tbody>
              {programmesPage.rows.map((p) => (
                <tr key={p.id}>
                  <td>{p.code}</td>
                  <td>{p.name}</td>
                  <td>{departmentName.get(p.departmentId) ?? p.departmentCode}</td>
                  <td>
                    <span className={`acad-status ${p.status === 'ACTIVE' ? 'acad-status-active' : 'acad-status-inactive'}`}>
                      {p.status === 'ACTIVE' ? 'Active' : 'Inactive'}
                    </span>
                  </td>
                  <td>
                    <button
                      type="button"
                      className="coord-link-button acad-row-action"
                      aria-label={`Edit programme ${p.code}`}
                      onClick={() => setDialog({ programme: p })}
                    >
                      Edit programme
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <Pagination label="Degree programmes pages" {...programmesPage.pagination} />
        </div>
      )}

      {dialog && (
        <ProgrammeDialog
          token={token}
          departments={departments}
          programme={dialog.programme}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
      {saved && <SavedDialog result={saved} onClose={() => setSaved(null)} />}
    </section>
  )
}
