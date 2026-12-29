import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { listBatches, listProgrammes, yearOfStudy } from '../../services/academicService'
import type { Batch, Programme } from '../../services/academicService'
import { useSemesters } from '../reports/useSemesters'
import BatchDialog from './BatchDialog'
import SavedDialog from './SavedDialog'
import type { SavedResult } from './SavedDialog'

type DialogState = { batch?: Batch } | null

/**
 * Figma 34 "Student Batches". "Year" is the year of study in the current (active) semester,
 * worked out from the intake year.
 */
export default function BatchesTab({ token }: { token: string }) {
  const { semesters } = useSemesters(token)
  const [programmes, setProgrammes] = useState<Programme[]>([])
  const [programmeId, setProgrammeId] = useState('')
  const [year, setYear] = useState('')
  const [search, setSearch] = useState('')
  const [batches, setBatches] = useState<Batch[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState<DialogState>(null)
  const [saved, setSaved] = useState<SavedResult | null>(null)

  // Active semester first (see listSemesters).
  const academicYear = semesters?.[0]?.academicYear ?? null

  useEffect(() => {
    let cancelled = false
    listProgrammes(token)
      .then((found) => {
        if (!cancelled) setProgrammes(found)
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
      listBatches(token, { search, degreeProgrammeId: programmeId })
        .then((found) => {
          if (!cancelled) setBatches(found)
        })
        .catch((e: Error) => {
          if (!cancelled) setError(e.message)
        })
    }, 250)
    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [token, search, programmeId, reload])

  const programmeName = useMemo(() => new Map(programmes.map((p) => [p.id, p.name])), [programmes])
  const studyYear = (b: Batch) => (academicYear ? yearOfStudy(b.intakeYear, academicYear) : null)
  const shown = batches?.filter((b) => !year || studyYear(b) === Number(year)) ?? null

  function done(result: SavedResult) {
    setDialog(null)
    setSaved(result)
    setReload((n) => n + 1)
  }

  const shownPage = usePagedRows(shown, (row) => row.id)

  return (
    <section className="coord-card" aria-labelledby="batches-title">
      <div className="coord-card-head">
        <h2 id="batches-title" className="coord-card-title">
          Student batches
        </h2>
        <button type="button" className="coord-button-primary acad-add-button" onClick={() => setDialog({})}>
          + Add Batch
        </button>
      </div>

      {error && (
        <p role="alert" className="coord-error">
          {error}
        </p>
      )}

      <div className="filter-row acad-filters">
        <select aria-label="Degree programme" value={programmeId} onChange={(e) => setProgrammeId(e.target.value)}>
          <option value="">All degree programmes</option>
          {programmes.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name}
            </option>
          ))}
        </select>
        <select
          aria-label="Year of study"
          value={year}
          disabled={!academicYear}
          onChange={(e) => setYear(e.target.value)}
        >
          <option value="">All academic years</option>
          {[1, 2, 3, 4].map((y) => (
            <option key={y} value={y}>
              Year {y}
            </option>
          ))}
        </select>
        <input
          type="search"
          aria-label="Search batches"
          placeholder="Search batches"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </div>

      {!shown && !error && <p role="status">Loading batches…</p>}
      {shown?.length === 0 && <p className="coord-muted">No batches match these filters.</p>}

      {shown && shown.length > 0 && (
        <div className="coord-table-wrapper">
          <table className="coord-table coord-table-figma acad-table" aria-label="Student batches">
            <colgroup>
              <col style={{ width: '17%' }} />
              <col style={{ width: '35%' }} />
              <col style={{ width: '15%' }} />
              <col style={{ width: '16%' }} />
              <col style={{ width: '17%' }} />
            </colgroup>
            <thead>
              <tr>
                <th scope="col">Batch</th>
                <th scope="col">Degree programme</th>
                <th scope="col">Year</th>
                <th scope="col">Batch size</th>
                <th scope="col">Action</th>
              </tr>
            </thead>
            <tbody>
              {shownPage.rows.map((b) => {
                const y = studyYear(b)
                return (
                  <tr key={b.id}>
                    <td>{b.name}</td>
                    <td>{programmeName.get(b.degreeProgrammeId) ?? b.degreeProgrammeCode}</td>
                    <td>{y === null ? '—' : `Year ${y}`}</td>
                    <td>{b.size} students</td>
                    <td>
                      <button
                        type="button"
                        className="coord-link-button acad-row-action"
                        aria-label={`Edit batch ${b.name}`}
                        onClick={() => setDialog({ batch: b })}
                      >
                        Edit batch
                      </button>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
          <Pagination label="Student batches pages" {...shownPage.pagination} />
        </div>
      )}

      {dialog && (
        <BatchDialog
          token={token}
          programmes={programmes}
          batch={dialog.batch}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}
      {saved && <SavedDialog result={saved} onClose={() => setSaved(null)} />}
    </section>
  )
}
