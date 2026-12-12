import type { Session } from '../../services/timetableService'
import Dialog from '../common/Dialog'
import { sessionLabel, sessionWhen } from './coordinatorText'

export type SessionAction = 'edit' | 'reschedule' | 'relocate' | 'cancel' | 'delete'

interface SessionDetailsDialogProps {
  session: Session
  /** False in a closed semester: only Close is offered. */
  canChange: boolean
  onAction: (action: SessionAction) => void
  onClose: () => void
}

/** Figma "Support / 03 / Session details": what a session is, and what can be done with it. */
export default function SessionDetailsDialog({ session, canChange, onAction, onClose }: SessionDetailsDialogProps) {
  return (
    <Dialog title="Session details" description={`${sessionLabel(session)}. ${sessionWhen(session)}.`} onClose={onClose}>
      <div className="coord-dialog-buttons">
        {canChange && (
          <>
            <button type="button" className="coord-button-primary" onClick={() => onAction('edit')}>
              Edit session
            </button>
            <button type="button" className="coord-button" onClick={() => onAction('reschedule')}>
              Reschedule
            </button>
            <button type="button" className="coord-button" onClick={() => onAction('relocate')}>
              Relocate
            </button>
            <button type="button" className="coord-button" onClick={() => onAction('cancel')}>
              Cancel session
            </button>
          </>
        )}
        <button type="button" className="coord-button" onClick={onClose}>
          Close
        </button>
        {canChange && (
          <button type="button" className="coord-button" onClick={() => onAction('delete')}>
            Delete session
          </button>
        )}
      </div>
    </Dialog>
  )
}
