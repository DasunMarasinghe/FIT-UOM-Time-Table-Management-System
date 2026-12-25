import { useEffect, useState } from 'react'
import type { HallState } from '../../services/hallDashboardService'
import { listUpcomingMaintenance } from '../../services/hallsService'
import type { Maintenance } from '../../services/hallsService'
import Dialog from '../../components/common/Dialog'
import { shortDate, sriLankaToday } from '../student/studentDates'

interface MaintenanceOverviewDialogProps {
  token: string
  hall: HallState
  onClose: () => void
}

const day = (instant: string) => shortDate(sriLankaToday(new Date(instant)))

/** Figma 15 "Hall maintenance overview": a read-only look at why a hall is closed. */
export default function MaintenanceOverviewDialog({ token, hall, onClose }: MaintenanceOverviewDialogProps) {
  const [records, setRecords] = useState<Maintenance[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let cancelled = false
    listUpcomingMaintenance(token, hall.hallId)
      .then((found) => {
        if (!cancelled) setRecords(found)
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, hall.hallId])

  return (
    <Dialog
      title="Hall maintenance overview"
      description="Read-only maintenance preview. Hall managers maintain these records."
      onClose={onClose}
    >
      {error && (
        <p role="alert" className="coord-error">
          {error}
        </p>
      )}
      {!records && !error && <p role="status">Loading maintenance…</p>}
      {records?.length === 0 && <p className="coord-muted">No maintenance is recorded for {hall.name}.</p>}
      {records?.map((m) => (
        <div key={m.id} className="coord-dialog-body">
          <p>
            {hall.name} · {m.reason}
          </p>
          <p>
            Unavailable during the recorded maintenance window ({day(m.startsAt)} to {day(m.endsAt)}).
          </p>
        </div>
      ))}
      <div className="coord-dialog-buttons">
        <button type="button" className="coord-button" onClick={onClose}>
          Close
        </button>
      </div>
    </Dialog>
  )
}
