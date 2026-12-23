import { useEffect, useState } from 'react'
import type { DisplacedSessions } from '../../services/hallDashboardService'
import { deleteMaintenance, getMaintenance } from '../../services/hallsService'
import type { Maintenance } from '../../services/hallsService'
import Dialog from '../../components/common/Dialog'
import { hhmm, shortDate } from '../student/studentDates'
import { maintenanceStatus, whenText } from './hallsText'

interface MaintenanceDetailsDialogProps {
  token: string
  record: Maintenance
  /** Opens the dialog that moves the affected classes. */
  onMove: (closure: DisplacedSessions) => void
  onDeleted: (message: string) => void
  onClose: () => void
}

/** Figma 24 "Details": one closure, the classes it affects, and what can be done about them. */
export default function MaintenanceDetailsDialog({
  token,
  record,
  onMove,
  onDeleted,
  onClose,
}: MaintenanceDetailsDialogProps) {
  const [loaded, setLoaded] = useState<Maintenance | null>(record.affectedClasses ? record : null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (record.affectedClasses) return
    let cancelled = false
    getMaintenance(token, record.id)
      .then((found) => {
        if (!cancelled) setLoaded(found)
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, record])

  const affected = loaded?.affectedClasses ?? []
  const finished = maintenanceStatus(record.startsAt, record.endsAt) === 'COMPLETED'

  async function remove() {
    if (!window.confirm(`Delete this maintenance record for ${record.hallName}? The hall becomes available again.`)) {
      return
    }
    setBusy(true)
    try {
      await deleteMaintenance(token, record.id)
      onDeleted(`Deleted the maintenance record for ${record.hallName}.`)
    } catch (e) {
      setBusy(false)
      setError((e as Error).message)
    }
  }

  return (
    <Dialog
      title={`Details — ${record.hallName}`}
      description="Hall managers maintain these records. Classes in the hall during the closure are listed below."
      onClose={onClose}
    >
      <div className="coord-dialog-body">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        <p>
          {record.hallName} · {record.reason}
        </p>
        <p>
          {whenText(record.startsAt)} to {whenText(record.endsAt)}
          {record.recordedByName ? ` · recorded by ${record.recordedByName}` : ''}
        </p>

        <h3 className="coord-card-title">Affected sessions</h3>
        {!loaded && !error && <p role="status">Loading affected sessions…</p>}
        {loaded && affected.length === 0 && (
          <p className="coord-muted">
            {finished ? 'This closure has ended.' : 'No upcoming class is affected.'}
          </p>
        )}
        {affected.length > 0 && (
          <ul className="settings-list" aria-label="Affected sessions">
            {affected.map((c) => (
              <li key={c.occurrenceId}>
                <span>
                  {c.subjectCode} · {c.batchName}
                  {c.groupNumber !== null ? ` · G${c.groupNumber}` : ''}
                </span>
                <span>
                  {shortDate(c.date)}, {hhmm(c.startTime)}–{hhmm(c.endTime)} · {c.lecturerName}
                </span>
              </li>
            ))}
          </ul>
        )}

        <div className="coord-dialog-buttons">
          {affected.length > 0 && !finished && (
            <button
              type="button"
              className="coord-button-primary"
              onClick={() =>
                onMove({
                  maintenanceId: record.id,
                  hallId: record.hallId,
                  hallName: record.hallName,
                  startsAt: record.startsAt,
                  endsAt: record.endsAt,
                  reason: record.reason,
                  classesAffected: affected.length,
                })
              }
            >
              Move classes
            </button>
          )}
          <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void remove()}>
            Delete record
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Close
          </button>
        </div>
      </div>
    </Dialog>
  )
}
