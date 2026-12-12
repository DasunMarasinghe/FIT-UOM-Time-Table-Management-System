import type { AvailabilityWindow } from '../../services/allocationService'
import { dayNames, summariseDay, teachingDays } from './availabilityText'

interface AvailabilityTableProps {
  windows: AvailabilityWindow[]
  /** Table name for screen readers, e.g. "Recurring availability". */
  label: string
}

/** Figma 20 "Recurring availability": Monday to Friday with morning, afternoon and notes. */
export default function AvailabilityTable({ windows, label }: AvailabilityTableProps) {
  return (
    <div className="coord-table-wrapper">
      <table className="coord-table coord-table-figma" aria-label={label}>
        <thead>
          <tr>
            <th scope="col">Day</th>
            <th scope="col">Morning</th>
            <th scope="col">Afternoon</th>
            <th scope="col">Notes</th>
          </tr>
        </thead>
        <tbody>
          {teachingDays.map((day) => {
            const s = summariseDay(windows, day)
            return (
              <tr key={day}>
                <th scope="row">{dayNames[day]}</th>
                <td>{s.morning}</td>
                <td>{s.afternoon}</td>
                <td>
                  {s.fullyAvailable && !s.notes ? (
                    <span className="coord-badge coord-badge-ok">Available</span>
                  ) : (
                    <span className={s.fullyAvailable ? undefined : 'coord-note-text'}>
                      {s.notes || 'Limited hours'}
                    </span>
                  )}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
