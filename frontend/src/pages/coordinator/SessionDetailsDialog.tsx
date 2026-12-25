import { Link } from 'react-router'
import type { Session } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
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
  if (session.source === 'EXAM') return <ExamDetails session={session} onClose={onClose} />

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

/**
 * A CA exam holds a class in each of its rooms, so it is moved or cancelled as a whole on the
 * CA Exams page; the builder's edit, move and delete actions would change only one room.
 */
function ExamDetails({ session, onClose }: { session: Session; onClose: () => void }) {
  const rooms = session.roomCount === 1 ? session.hallName : `${session.roomCount} rooms`
  const description =
    `CA exam: ${session.subjectCode} · ${session.batchName} · ${session.lecturerName} · ${rooms}. ` +
    `${sessionWhen(session)}. Move or cancel it on the CA Exams page.`

  return (
    <Dialog title="CA exam details" description={description} onClose={onClose}>
      <div className="coord-dialog-buttons">
        {session.examId && (
          <Link className="coord-button-primary" to={`/exams/${session.examId}`}>
            Open CA exam
          </Link>
        )}
        <button type="button" className="coord-button" onClick={onClose}>
          Close
        </button>
      </div>
    </Dialog>
  )
}
