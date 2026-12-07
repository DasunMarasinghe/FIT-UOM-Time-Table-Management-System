import type { SessionType, StudentClass } from '../../services/studentService'
import { hhmm, shortDate } from './studentDates'

const typeLabels: Record<SessionType, string> = {
  LECTURE: 'Lecture',
  LAB: 'Lab',
  TUTORIAL: 'Tutorial',
}

interface ClassTableProps {
  classes: StudentClass[]
  /** Accessible name of the table, e.g. "Today's classes". */
  label: string
  showDate?: boolean
}

export default function ClassTable({ classes, label, showDate = false }: ClassTableProps) {
  return (
    <div className="student-table-wrapper">
      <table className="student-table" aria-label={label}>
        <thead>
          <tr>
            {showDate && <th scope="col">Date</th>}
            <th scope="col">Time</th>
            <th scope="col">Subject</th>
            <th scope="col">Type</th>
            <th scope="col">Lecturer</th>
            <th scope="col">Where</th>
            <th scope="col">Status</th>
          </tr>
        </thead>
        <tbody>
          {classes.map((c) => {
            const cancelled = c.status === 'CANCELLED'
            return (
              <tr key={c.id} className={cancelled ? 'student-class-cancelled' : undefined}>
                {showDate && <td>{shortDate(c.date)}</td>}
                <td>
                  {hhmm(c.startTime)}–{hhmm(c.endTime)}
                </td>
                <td className="student-subject">{c.subjectCode}</td>
                <td>
                  {typeLabels[c.sessionType] ?? c.sessionType}
                  {c.groupNumber !== null && ` · G${c.groupNumber}`}
                </td>
                <td>{c.lecturerName}</td>
                <td>{c.isOnline ? 'Online' : 'On campus'}</td>
                <td>
                  <span className={`student-status student-status-${c.status.toLowerCase()}`}>
                    {cancelled ? 'Cancelled' : c.status === 'MOVED' ? 'Moved' : 'Scheduled'}
                  </span>
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
