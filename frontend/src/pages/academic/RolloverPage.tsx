import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { formatDate, listAcademicSemesters, previewRollover, semesterName } from '../../services/academicService'
import type { RolloverPreview, RolloverReport, Semester } from '../../services/academicService'
import RolloverDialog from './RolloverDialog'
import SavedDialog from './SavedDialog'
import { statusLabels, weekPatternLabels } from './academicText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './AcademicPages.css'

interface Preview {
  key: string
  counts: RolloverPreview
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`
const dates = (s: Semester) => `${formatDate(s.startDate)} – ${formatDate(s.endDate)}`

/**
 * Figma 10 "Semester Rollover": copy a semester's offerings, allocations and weekly sessions into
 * an empty draft semester, batches moving on to the next intake, then review what to fix.
 */
export default function RolloverPage() {
  const { token } = useAuth()
  const [semesters, setSemesters] = useState<Semester[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [sourceId, setSourceId] = useState<string | null>(null)
  const [targetId, setTargetId] = useState<string | null>(null)
  const [preview, setPreview] = useState<Preview | null>(null)
  const [previewing, setPreviewing] = useState(false)
  const [confirming, setConfirming] = useState(false)
  const [report, setReport] = useState<RolloverReport | null>(null)
  const [showCreated, setShowCreated] = useState(false)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listAcademicSemesters(token)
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

  // Defaults: copy from the active semester into the next draft one.
  const all = semesters ?? []
  const source = all.find((s) => s.id === sourceId) ?? all.find((s) => s.status === 'ACTIVE') ?? all[0]
  const drafts = all.filter((s) => s.status === 'DRAFT' && s.id !== source?.id)
  const target =
    drafts.find((s) => s.id === targetId) ??
    [...drafts].reverse().find((s) => source && s.startDate > source.startDate) ??
    drafts[0]

  const key = `${source?.id}|${target?.id}`
  const shownPreview = preview?.key === key ? preview.counts : null
  const targetNotEmpty = (shownPreview?.targetOfferings ?? 0) > 0

  async function runPreview() {
    if (!token || !source || !target) return
    setPreviewing(true)
    setError(null)
    try {
      setPreview({ key, counts: await previewRollover(token, source.id, target.id) })
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setPreviewing(false)
    }
  }

  function done(result: RolloverReport) {
    setConfirming(false)
    setReport(result)
    setShowCreated(true)
    setPreview(null)
  }

  return (
    <>
      <PageHeader title="Semester Rollover" subtitle="Clone a previous timetable and review it for the new semester" />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        <section className="coord-card" aria-labelledby="setup-title">
          <h2 id="setup-title" className="coord-card-title acad-card-title-gap">
            Prepare the next semester
          </h2>

          {!semesters && !error && <p role="status">Loading semesters…</p>}
          {semesters && drafts.length === 0 && (
            <p className="coord-warning-box">
              There is no draft semester to copy into. Add one on the{' '}
              <Link className="coord-link" to="/admin/calendar">
                Academic Calendar
              </Link>{' '}
              first.
            </p>
          )}

          {source && (
            <div className="acad-rollover-pickers">
              <select
                aria-label="Source semester"
                value={source.id}
                onChange={(e) => {
                  setSourceId(e.target.value)
                  setReport(null)
                }}
              >
                {all.map((s) => (
                  <option key={s.id} value={s.id}>
                    Source: {semesterName(s)} ({statusLabels[s.status].toLowerCase()})
                  </option>
                ))}
              </select>
              <select
                aria-label="Target semester"
                value={target?.id ?? ''}
                disabled={drafts.length === 0}
                onChange={(e) => {
                  setTargetId(e.target.value)
                  setReport(null)
                }}
              >
                {drafts.length === 0 && <option value="">Target: no draft semester</option>}
                {drafts.map((s) => (
                  <option key={s.id} value={s.id}>
                    Target: {semesterName(s)}
                  </option>
                ))}
              </select>
            </div>
          )}

          <p className="coord-muted acad-rollover-text">
            Copy weekly sessions and lecturer allocations as a draft for review.
          </p>
          <div className="coord-actions">
            <button
              type="button"
              className="coord-button-primary acad-preview-button"
              disabled={!source || !target || previewing}
              onClick={() => void runPreview()}
            >
              {previewing ? 'Previewing…' : 'Preview Rollover'}
            </button>
            {shownPreview && (
              <button
                type="button"
                className="coord-button acad-preview-button"
                disabled={targetNotEmpty}
                onClick={() => setConfirming(true)}
              >
                Create draft timetable…
              </button>
            )}
          </div>
        </section>

        {shownPreview && source && target && (
          <section className="coord-card" aria-labelledby="preview-title">
            <h2 id="preview-title" className="coord-card-title acad-card-title-gap">
              Preview summary
            </h2>
            {targetNotEmpty && (
              <p role="alert" className="coord-error acad-card-title-gap">
                {semesterName(target)} already has{' '}
                {plural(shownPreview.targetOfferings, 'subject offering', 'subject offerings')}. Rollover only
                copies into an empty draft semester.
              </p>
            )}
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma acad-table" aria-label="Preview summary">
                <thead>
                  <tr>
                    <th scope="col">Item</th>
                    <th scope="col">Source</th>
                    <th scope="col">Target / Review</th>
                  </tr>
                </thead>
                <tbody>
                  <tr>
                    <td>Subject offerings</td>
                    <td>{plural(shownPreview.offerings, 'offering', 'offerings')}</td>
                    <td>Each batch moves on to the next intake</td>
                  </tr>
                  <tr>
                    <td>Weekly sessions</td>
                    <td>{plural(shownPreview.sessions, 'session', 'sessions')}</td>
                    <td>Draft sessions, each checked for clashes</td>
                  </tr>
                  <tr>
                    <td>Lecturer allocations</td>
                    <td>{plural(shownPreview.allocations, 'allocation', 'allocations')}</td>
                    <td>Recheck weekly availability</td>
                  </tr>
                  <tr>
                    <td>Halls and capacity</td>
                    <td>{plural(shownPreview.halls, 'hall', 'halls')}</td>
                    <td>Recheck maintenance and capacity</td>
                  </tr>
                  <tr>
                    <td>Calendar and recurrence</td>
                    <td>Semester {source.number} dates ({dates(source)})</td>
                    <td>
                      Apply target dates ({dates(target)}) and {weekPatternLabels[target.weekPattern].toLowerCase()}{' '}
                      pattern
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          </section>
        )}

        {report && <RolloverResult report={report} />}

        <section className="coord-card" aria-labelledby="validate-title">
          <h2 id="validate-title" className="acad-related-title">
            Validate before publishing
          </h2>
          <p className="coord-muted acad-related-text">
            Cloned sessions remain draft. Check batch clashes, lecturers, allocations, availability, halls and
            capacity across the complete recurring series.
          </p>
        </section>
      </div>

      {confirming && token && source && target && (
        <RolloverDialog
          token={token}
          source={source}
          target={target}
          onDone={done}
          onClose={() => setConfirming(false)}
        />
      )}
      {showCreated && report && (
        <SavedDialog
          result={{
            title: 'Draft timetable created',
            message:
              report.clashes.length > 0
                ? `All copied sessions require revalidation before publishing. ${plural(report.clashes.length, 'session clashes', 'sessions clash')} and needs fixing.`
                : 'All copied sessions require revalidation before publishing.',
          }}
          onClose={() => setShowCreated(false)}
        />
      )}
    </>
  )
}

/** What the rollover copied, skipped, and which copied sessions now clash. */
function RolloverResult({ report }: { report: RolloverReport }) {
  return (
    <section className="coord-card" aria-labelledby="result-title">
      <div className="coord-card-head">
        <h2 id="result-title" className="coord-card-title">
          Rollover result
        </h2>
        <Link
          className="coord-link"
          to={`/coordinator/timetable?semesterId=${encodeURIComponent(report.targetSemesterId)}`}
        >
          Open the draft timetable →
        </Link>
      </div>

      <p role="status" className="coord-success">
        Copied {plural(report.offeringsCopied, 'offering', 'offerings')},{' '}
        {plural(report.allocationsCopied, 'allocation', 'allocations')} and{' '}
        {plural(report.sessionsCopied, 'session', 'sessions')}, creating{' '}
        {plural(report.classesCreated, 'class', 'classes')}. Batches moved on by{' '}
        {plural(report.yearShift, 'year', 'years')}.
      </p>

      {report.clashes.length > 0 && (
        <div className="coord-warning-box acad-result-block">
          <p>
            {plural(report.clashes.length, 'session was', 'sessions were')} copied without classes because they
            clash. Fix them in{' '}
            <Link
              className="coord-link"
              to={`/coordinator/problems?semesterId=${encodeURIComponent(report.targetSemesterId)}`}
            >
              Clash Resolution
            </Link>{' '}
            before making the semester active.
          </p>
          <ul>
            {report.clashes.map((c) => (
              <li key={c.sessionId}>
                {c.item}: {c.problems.join(' ')}
              </li>
            ))}
          </ul>
        </div>
      )}

      {report.skipped.length > 0 && (
        <div className="acad-result-block">
          <h3 className="acad-availability-title">Not copied</h3>
          <ul className="acad-availability-list">
            {report.skipped.map((s, i) => (
              <li key={`${s.kind}-${i}`}>
                {s.item}: {s.reason}
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  )
}
