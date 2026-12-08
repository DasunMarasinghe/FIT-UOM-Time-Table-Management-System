import type { Semester } from '../../services/timetableService'
import { semesterLabel } from './coordinatorText'

interface SemesterPickerProps {
  semesters: Semester[]
  value: string
  onChange: (semesterId: string) => void
}

export default function SemesterPicker({ semesters, value, onChange }: SemesterPickerProps) {
  return (
    <label className="coord-field">
      <span>Semester</span>
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        {semesters.map((s) => (
          <option key={s.id} value={s.id}>
            {semesterLabel(s)}
          </option>
        ))}
      </select>
    </label>
  )
}
