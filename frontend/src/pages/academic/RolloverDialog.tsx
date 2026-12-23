import { useState } from 'react'
import { runRollover, semesterName } from '../../services/academicService'
import type { RolloverReport, Semester } from '../../services/academicService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'

interface RolloverDialogProps {
  token: string
  source: Semester
  target: Semester
  onDone: (report: RolloverReport) => void
  onClose: () => void
}

/** Figma 10 "Confirm semester rollover": source, target and what is copied, then run it. */
export default function RolloverDialog({ token, source, target, onDone, onClose }: RolloverDialogProps) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function run() {
    setBusy(true)
    setError(null)
    try {
      onDone(await runRollover(token, source.id, target.id))
    } catch (e) {
      setBusy(false)
      // 409 TARGET_NOT_DRAFT, TARGET_NOT_EMPTY or INVALID_ROLLOVER explain themselves.
      setError((e as Error).message)
    }
  }

  return (
    <Dialog
      title="Confirm semester rollover"
      description="The copy is a draft: nothing changes for students or lecturers until the target semester is made active."
      onClose={onClose}
    >
      <div className="coord-dialog-body">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        <Field label="Source semester">{(input) => <input {...input} readOnly value={semesterName(source)} />}</Field>
        <Field label="Target semester">{(input) => <input {...input} readOnly value={semesterName(target)} />}</Field>
        <Field label="Copy">
          {(input) => (
            <input {...input} readOnly value="Subject offerings, lecturer allocations and weekly sessions" />
          )}
        </Field>

        <div className="coord-dialog-buttons">
          <button type="button" className="coord-button-primary" disabled={busy} onClick={() => void run()}>
            {busy ? 'Creating draft timetable…' : 'Create draft timetable'}
          </button>
          <button type="button" className="coord-button" disabled={busy} onClick={onClose}>
            Cancel
          </button>
        </div>
      </div>
    </Dialog>
  )
}
