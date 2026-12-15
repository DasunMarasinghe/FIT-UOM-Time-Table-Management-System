import { useEffect, useMemo, useState } from 'react'
import { listDepartments, listSubjects } from '../../services/academicService'
import type { Department, Subject } from '../../services/academicService'
import { listOfferings } from '../../services/timetableService'
import type { Offering } from '../../services/timetableService'
import Dialog from '../common/Dialog'
import { semesterLabel } from '../coordinator/coordinatorText'
import { useSemesters } from '../reports/useSemesters'
import SubjectDialog from './SubjectDialog'

type DialogState = { subject?: Subject } | null

interface Loaded<T> {
  key: string
  items: T
}

/**
 * The Subjects tab of Figma 13. A subject has no size of its own: "Expected size" adds up
 * the expected students of the subject's offerings in the chosen semester.
 */
export default function SubjectsTab({ token }: { token: string }) {
  const { semesters, error: semestersError } = useSemesters(token)
  const [departments, setDepartments] = useState<Department[]>([])
  const [search, setSearch] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [chosenSemester, setChosenSemester] = useState<string | null>(null)
  const [subjects, setSubjects] = useState<Loaded<Subject[]> | null>(null)
  const [offerings, setOfferings] = useState<Loaded<Offering[]> | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState<DialogState>(null)
  const [saved, setSaved] = useState<{ title: string; message: string } | null>(null)

  // The active semester until the admin picks another one.
  const semesterId = chosenSemester ?? semesters?.[0]?.id ?? ''
  const subjectsKey = `${search}|${departmentId}|${reload}`
  const offeringsKey = `${semesterId}|${reload}`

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
      listSubjects(token, { search, departmentId })
        .then((items) => {
          if (!cancelled) setSubjects({ key: subjectsKey, items })
        })
        .catch((e: Error) => {
          if (!cancelled) setError(e.message)
        })
    }, 250)
    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [token, search, departmentId, subjectsKey])

  useEffect(() => {
    if (!semesterId) return
    let cancelled = false
    listOfferings(token, semesterId)
      .then((items) => {
        if (!cancelled) setOfferings({ key: offeringsKey, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semesterId, offeringsKey])

  const departmentName = useMemo(() => new Map(departments.map((d) => [d.id, d.name])), [departments])

  // Subject code -> expected students in the chosen semester (all its batches together).
  const expected = useMemo(() => {
    const totals = new Map<string, number>()
    if (offerings?.key !== offeringsKey) return null
    for (const o of offerings.items) {
      totals.set(o.subjectCode, (totals.get(o.subjectCode) ?? 0) + o.expectedStudents)
    }
    return totals
  }, [offerings, offeringsKey])

  const list = subjects?.items ?? null

  function done(result: { title: string; message: string }) {
    setDialog(null)
    setSaved(result)
    setReload((n) => n + 1)
  }

  function expectedSize(subject: Subject) {
    if (!semesterId) return '—'
    if (!expected) return '…'
    const total = expected.get(subject.code)
    return total === undefined ? 'Not offered' : `${total} students`
  }

  return (
    <section className="coord-card" aria-labelledby="subjects-title">
      <div className="coord-card-head">
        <h2 id="subjects-title" className="coord-card-title">
          Subjects
        </h2>
        <button type="button" className="coord-button-primary acad-add-button" onClick={() => setDialog({})}>
          + Add Subject
        </button>
      </div>

      {(error || semestersError) && (
        <p role="alert" className="coord-error">
          {error ?? semestersError}
        </p>
      )}

      <div className="filter-row acad-filters">
        <input
          type="search"
          aria-label="Search subjects"
          placeholder="Search code or name"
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
          aria-label="Semester for expected size"
          value={semesterId}
          onChange={(e) => setChosenSemester(e.target.value)}
        >
          {semesters?.length === 0 && <option value="">No semesters yet</option>}
          {semesters?.map((s) => (
            <option key={s.id} value={s.id}>
              {semesterLabel(s)}
            </option>
          ))}
        </select>
      </div>

      {!list && !error && <p role="status">Loading subjects…</p>}
      {list?.length === 0 && <p className="coord-muted">No subjects match these filters.</p>}

      {list && list.length > 0 && (
        <div className="coord-table-wrapper">
          <table className="coord-table coord-table-figma acad-table" aria-label="Subjects">
            <thead>
              <tr>
                <th scope="col">Code</th>
                <th scope="col">Subject</th>
                <th scope="col">Department</th>
                <th scope="col">Expected size</th>
                <th scope="col">Action</th>
              </tr>
            </thead>
            <tbody>
              {list.map((s) => (
                <tr key={s.id}>
                  <td>{s.code}</td>
                  <td>{s.name}</td>
                  <td>{departmentName.get(s.departmentId) ?? s.departmentCode}</td>
                  <td>{expectedSize(s)}</td>
                  <td>
                    <button
                      type="button"
                      className="coord-link-button acad-row-action"
                      aria-label={`Edit ${s.code}`}
                      onClick={() => setDialog({ subject: s })}
                    >
                      Edit
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {dialog && (
        <SubjectDialog
          token={token}
          departments={departments}
          subject={dialog.subject}
          onDone={done}
          onClose={() => setDialog(null)}
        />
      )}

      {saved && (
        <Dialog title={saved.title} description={saved.message} onClose={() => setSaved(null)}>
          <div className="coord-dialog-buttons">
            <button type="button" className="coord-button-primary" onClick={() => setSaved(null)}>
              Continue
            </button>
          </div>
        </Dialog>
      )}
    </section>
  )
}
