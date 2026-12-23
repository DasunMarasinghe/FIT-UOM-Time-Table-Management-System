import { useEffect, useState } from 'react'
import { applyRelocationPlan, fetchRelocationPlan } from '../../services/hallDashboardService'
import type { DisplacedSessions, RelocationPlan } from '../../services/hallDashboardService'
import Dialog from '../../components/common/Dialog'
import { hhmm, shortDate } from '../student/studentDates'

interface RelocationDialogProps {
  token: string
  closure: DisplacedSessions
  onDone: (message: string) => void
  onClose: () => void
}

/** Shows where each affected class would go, and moves them when the manager agrees. */
export default function RelocationDialog({ token, closure, onDone, onClose }: RelocationDialogProps) {
  const [plan, setPlan] = useState<RelocationPlan | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let stopped = false
    fetchRelocationPlan(token, closure.maintenanceId)
      .then((found) => {
        if (!stopped) setPlan(found)
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, closure.maintenanceId])

  async function apply() {
    setBusy(true)
    setError(null)
    try {
      const result = await applyRelocationPlan(token, closure.maintenanceId)
      const left = result.notPlaced + result.failed
      onDone(
        `Moved ${result.moved} class${result.moved === 1 ? '' : 'es'} out of ${closure.hallName}.` +
          (left ? ` ${left} could not be moved; ask the coordinator to reschedule.` : ''),
      )
    } catch (e) {
      setBusy(false)
      setError((e as Error).message)
    }
  }

  return (
    <Dialog
      title={`Move classes — ${closure.hallName}`}
      description="Students and lecturers are notified of each class that moves."
      onClose={onClose}
    >
      <div className="coord-dialog-body">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!plan && !error && <p role="status">Planning…</p>}
        {plan && (
          <ul className="settings-list" aria-label="Proposed moves">
            {plan.moves.map((move) => (
              <li key={move.class.occurrenceId}>
                <span>
                  {move.class.subjectCode} · {move.class.batchName} · {shortDate(move.class.date)},{' '}
                  {hhmm(move.class.startTime)}
                </span>
                <span>{move.newHall ? `→ ${move.newHall.hallName}` : (move.note ?? 'No free hall')}</span>
              </li>
            ))}
          </ul>
        )}
        <div className="coord-dialog-buttons">
          <button
            type="button"
            className="coord-button-primary"
            disabled={busy || !plan || plan.placedCount === 0}
            onClick={() => void apply()}
          >
            Move classes
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Close
          </button>
        </div>
      </div>
    </Dialog>
  )
}
