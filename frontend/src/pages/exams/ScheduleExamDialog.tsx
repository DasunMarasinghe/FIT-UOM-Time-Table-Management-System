import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../services/apiClient'
import { listAllocations } from '../../services/allocationService'
import { bookExam, findExamOptions, moveExam } from '../../services/examsService'
import type { Exam, ExamOption, ExamOptions, ExamWeekday, VenueType } from '../../services/examsService'
import { listOfferings } from '../../services/timetableService'
import type { Offering, Semester } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { hhmm, sriLankaToday } from '../student/studentDates'
import {
  examDate,
  examLengths,
  lengthLabel,
  maxSearchWeeks,
  roomCount,
  semesterWeeks,
  venueHints,
  venueLabels,
  weekdayLabels,
} from './examText'

interface ScheduleExamDialogProps {
  token: string
  semester: Semester
  /** A lecturer schedules exams for the subjects they are allocated to; a coordinator for any. */
  lecturerId: string | null
  /** Moving an exam: its subject, length and venue stay; a new time and rooms are chosen. */
  moving?: Exam
  /** Called after booking or moving, with the exam. */
  onBooked: (exam: Exam) => void
  onClose: () => void
}

type Step = 1 | 2 | 3 | 'done'

const steps = ['Exam details', 'Pick a time', 'Review rooms'] as const
const weekdays: ExamWeekday[] = ['MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY']
const margins = [0, 10, 20]

const optionKey = (o: ExamOption) => `${o.date} ${o.startTime}`

/** Figma 40A–40C: "Schedule CA exam" in three steps, then a "Booked" confirmation. */
export default function ScheduleExamDialog({
  token,
  semester,
  lecturerId,
  moving,
  onBooked,
  onClose,
}: ScheduleExamDialogProps) {
  const weeks = useMemo(() => semesterWeeks(semester), [semester])
  const firstWeek = useMemo(() => {
    const today = sriLankaToday()
    const index = weeks.findIndex((w) => w.monday > today)
    return index === -1 ? Math.max(weeks.length - 1, 0) : index
  }, [weeks])

  const [offerings, setOfferings] = useState<Offering[] | null>(moving ? [] : null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [step, setStep] = useState<Step>(1)
  const [offeringId, setOfferingId] = useState(moving?.offeringId ?? '')
  const [minutes, setMinutes] = useState<number>(moving?.durationMinutes ?? 90)
  const [venue, setVenue] = useState<VenueType>(moving?.venueType ?? 'COMPUTER_LAB')
  const [fromWeek, setFromWeek] = useState(firstWeek)
  const [toWeek, setToWeek] = useState(Math.min(firstWeek + 2, Math.max(weeks.length - 1, 0)))
  const [days, setDays] = useState<ExamWeekday[]>([])
  const [margin, setMargin] = useState(moving?.seatMarginPercent ?? 0)
  const [found, setFound] = useState<ExamOptions | null>(null)
  const [chosen, setChosen] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [booked, setBooked] = useState<{ exam: Exam; unseated: string[] } | null>(null)

  // The subjects this person may schedule: their own as a lecturer, every one as a coordinator.
  useEffect(() => {
    if (moving) return
    let stopped = false
    async function load() {
      const all = await listOfferings(token, semester.id)
      if (!lecturerId) return all
      const allocated = await listAllocations(token, { lecturerId, semesterId: semester.id })
      const ids = new Set(allocated.map((a) => a.offeringId))
      return all.filter((o) => ids.has(o.id))
    }
    load()
      .then((list) => {
        if (stopped) return
        setOfferings(list)
        setOfferingId(list[0]?.id ?? '')
      })
      .catch((e: Error) => {
        if (!stopped) setLoadError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, semester.id, lecturerId, moving])

  const offering = offerings?.find((o) => o.id === offeringId)
  const subjectLabel = moving
    ? `${moving.subjectCode} · ${moving.subjectName} — ${moving.batchName}`
    : offering
      ? `${offering.subjectCode} · ${offering.subjectName} — ${offering.batchName}`
      : ''
  const option = found?.options.find((o) => optionKey(o) === chosen)
  const weeksTooLong = toWeek - fromWeek + 1 > maxSearchWeeks
  const weeksBackwards = toWeek < fromWeek

  async function search(message: string | null = null) {
    if (!offeringId || weeks.length === 0) return
    setBusy(true)
    setError(null)
    try {
      const result = await findExamOptions(token, {
        offeringId,
        durationMinutes: minutes,
        venueType: venue,
        from: weeks[fromWeek].monday,
        to: weeks[toWeek].friday,
        ...(days.length ? { days } : {}),
        seatMarginPercent: margin,
      })
      setFound(result)
      setChosen(result.options[0] ? optionKey(result.options[0]) : '')
      setStep(2)
      setError(message)
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  async function confirm() {
    if (!option) return
    setBusy(true)
    setError(null)
    const time = { date: option.date, startTime: option.startTime, hallIds: option.rooms.map((r) => r.hallId) }
    try {
      const result = moving
        ? await moveExam(token, moving.id, time)
        : await bookExam(token, {
            offeringId,
            durationMinutes: minutes,
            venueType: venue,
            seatMarginPercent: margin,
            ...time,
          })
      setBooked({ exam: result.exam, unseated: result.unseatedStudents })
      setStep('done')
      onBooked(result.exam)
    } catch (e) {
      if (e instanceof ApiError && e.code === 'EXAM_CLASH') {
        // Someone took the time or a room meanwhile: search again and let them pick another.
        await search(`${e.message} The times below are up to date.`)
        return
      }
      setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  const toggleDay = (day: ExamWeekday) =>
    setDays((current) => (current.includes(day) ? current.filter((d) => d !== day) : [...current, day]))

  const title = moving ? 'Move CA exam' : 'Schedule CA exam'
  const seated = option?.rooms.reduce((sum, r) => sum + r.studentCount, 0) ?? 0

  if (step === 'done' && booked) {
    const exam = booked.exam
    return (
      <Dialog title={moving ? 'Exam moved' : 'Booked'} onClose={onClose}>
        <div className="coord-dialog-body">
          <p role="status" className="coord-success">
            {exam.subjectCode} CA exam for {exam.batchName} is booked for {examDate(exam.date)},{' '}
            {hhmm(exam.startTime)}–{hhmm(exam.endTime)} in {roomCount(exam.venueType, exam.rooms.length)}.{' '}
            {exam.seatedStudents} students are seated by index number.
          </p>
          {booked.unseated.length > 0 && (
            <p className="coord-warning-box">
              {booked.unseated.length} {booked.unseated.length === 1 ? 'student has' : 'students have'} no index
              number and {booked.unseated.length === 1 ? 'is' : 'are'} not seated.
            </p>
          )}
          <div className="coord-dialog-buttons">
            <Link className="coord-button-primary" to={`/exams/${exam.id}`} onClick={onClose}>
              View seating
            </Link>
            <button type="button" className="coord-button" onClick={onClose}>
              Close
            </button>
          </div>
        </div>
      </Dialog>
    )
  }

  const current = step === 'done' ? 3 : step

  return (
    <Dialog title={title} onClose={onClose}>
      <div className="coord-dialog-body">
        <ol className="exam-steps" aria-label="Steps">
          {steps.map((label, i) => (
            <li
              key={label}
              className={i + 1 <= current ? 'exam-step exam-step-reached' : 'exam-step'}
              aria-current={i + 1 === current ? 'step' : undefined}
            >
              {label}
            </li>
          ))}
        </ol>

        {(error || loadError) && (
          <p role="alert" className="coord-error">
            {error ?? loadError}
          </p>
        )}

        {step === 1 && (
          <form
            aria-label="Exam details"
            noValidate
            onSubmit={(e) => {
              e.preventDefault()
              void search()
            }}
          >
            {!offerings && !loadError && <p role="status">Loading…</p>}
            {offerings && !moving && offerings.length === 0 && (
              <p className="coord-muted">
                {lecturerId
                  ? 'You have no subjects allocated in this semester yet.'
                  : 'There are no subjects in this semester yet.'}
              </p>
            )}

            {moving ? (
              <p className="exam-chip">
                {subjectLabel} · {lengthLabel(minutes)} · {venueLabels[venue]}
              </p>
            ) : (
              offerings &&
              offerings.length > 0 && (
                <>
                  <Field required label="Subject and batch">
                    {(input) => (
                      <select {...input} value={offeringId} onChange={(e) => setOfferingId(e.target.value)}>
                        {offerings.map((o) => (
                          <option key={o.id} value={o.id}>
                            {o.subjectCode} · {o.subjectName} — {o.batchName} ({o.expectedStudents} students)
                          </option>
                        ))}
                      </select>
                    )}
                  </Field>

                  <fieldset className="exam-fieldset">
                    <legend>Exam length</legend>
                    <div className="exam-toggles">
                      {examLengths.map((m) => (
                        <button
                          key={m}
                          type="button"
                          className="exam-toggle"
                          aria-pressed={minutes === m}
                          onClick={() => setMinutes(m)}
                        >
                          {lengthLabel(m)}
                        </button>
                      ))}
                    </div>
                  </fieldset>

                  <fieldset className="exam-fieldset">
                    <legend>Venue type</legend>
                    <div className="exam-venues">
                      {(Object.keys(venueLabels) as VenueType[]).map((v) => (
                        <label key={v} className={venue === v ? 'exam-venue exam-venue-chosen' : 'exam-venue'}>
                          <input
                            type="radio"
                            name="venue"
                            value={v}
                            checked={venue === v}
                            onChange={() => setVenue(v)}
                          />
                          <span className="exam-venue-name">{venueLabels[v]}</span>
                          <span className="coord-muted">{venueHints[v]}</span>
                        </label>
                      ))}
                    </div>
                  </fieldset>
                </>
              )
            )}

            {weeks.length > 0 && (
              <>
                <div className="exam-row">
                  <Field required label="Search from">
                    {(input) => (
                      <select {...input} value={fromWeek} onChange={(e) => setFromWeek(Number(e.target.value))}>
                        {weeks.map((w, i) => (
                          <option key={w.monday} value={i}>
                            {w.label}
                          </option>
                        ))}
                      </select>
                    )}
                  </Field>
                  <Field required
                    label="To"
                    error={
                      weeksBackwards
                        ? 'Choose a week on or after the first one.'
                        : weeksTooLong
                          ? `Search at most ${maxSearchWeeks} weeks at a time.`
                          : undefined
                    }
                  >
                    {(input) => (
                      <select {...input} value={toWeek} onChange={(e) => setToWeek(Number(e.target.value))}>
                        {weeks.map((w, i) => (
                          <option key={w.monday} value={i}>
                            {w.label}
                          </option>
                        ))}
                      </select>
                    )}
                  </Field>
                </div>

                <fieldset className="exam-fieldset">
                  <legend>Preferred days (optional)</legend>
                  <div className="exam-toggles">
                    {weekdays.map((d) => (
                      <button
                        key={d}
                        type="button"
                        className="exam-toggle exam-chip-toggle"
                        aria-pressed={days.includes(d)}
                        onClick={() => toggleDay(d)}
                      >
                        {weekdayLabels[d]}
                      </button>
                    ))}
                  </div>
                </fieldset>
              </>
            )}

            {!moving && (
              <Field label="Keep seats empty in each room">
                {(input) => (
                  <select {...input} value={margin} onChange={(e) => setMargin(Number(e.target.value))}>
                    {margins.map((m) => (
                      <option key={m} value={m}>
                        {m === 0 ? 'None: fill rooms to capacity' : `${m}% of the seats`}
                      </option>
                    ))}
                  </select>
                )}
              </Field>
            )}

            <div className="coord-dialog-buttons">
              <button
                type="submit"
                className="coord-button-primary"
                disabled={busy || !offeringId || weeks.length === 0 || weeksTooLong || weeksBackwards}
              >
                {busy ? 'Searching…' : 'Find free times'}
              </button>
              <button type="button" className="coord-button" onClick={onClose}>
                Cancel
              </button>
            </div>
          </form>
        )}

        {step === 2 && found && (
          <form
            aria-label="Pick a time"
            onSubmit={(e) => {
              e.preventDefault()
              if (option) setStep(3)
            }}
          >
            <p className="exam-chip">
              {found.subjectCode} · {lengthLabel(minutes)} · {venueLabels[venue]} · {found.students} students
            </p>

            {found.options.length === 0 ? (
              <p className="coord-muted" role="status">
                No free time fits. Try more weeks, a shorter exam or the other venue type.
              </p>
            ) : (
              <fieldset className="exam-fieldset">
                <legend className="visually-hidden">Exam time</legend>
                <div className="exam-options">
                  {found.options.map((o, i) => {
                    const key = optionKey(o)
                    return (
                      <label key={key} className={key === chosen ? 'exam-option exam-option-chosen' : 'exam-option'}>
                        <input
                          type="radio"
                          name="time"
                          value={key}
                          checked={key === chosen}
                          onChange={() => setChosen(key)}
                        />
                        <span className="exam-option-text">
                          <strong>
                            {examDate(o.date)}, {hhmm(o.startTime)}–{hhmm(o.endTime)}
                          </strong>
                          <span className="coord-muted">
                            {roomCount(venue, o.rooms.length)} · {o.totalSeats} seats ·{' '}
                            {o.oneBuilding ? 'one building' : 'more than one building'}
                          </span>
                        </span>
                        {i === 0 && <span className="exam-tag">Best fit</span>}
                      </label>
                    )
                  })}
                </div>
              </fieldset>
            )}

            <p className="coord-muted">
              Times when the batch has a class, you are busy, or {venue === 'COMPUTER_LAB' ? 'labs' : 'halls'} are
              closed are not shown.
            </p>

            <div className="coord-dialog-buttons">
              <button type="submit" className="coord-button-primary" disabled={!option}>
                Continue
              </button>
              <button type="button" className="coord-button" onClick={() => setStep(1)}>
                Back
              </button>
            </div>
          </form>
        )}

        {step === 3 && found && option && (
          <div>
            <p className="exam-chip">
              {examDate(option.date)} · {hhmm(option.startTime)}–{hhmm(option.endTime)} · {found.students} students ·{' '}
              {roomCount(venue, option.rooms.length)}
            </p>

            <div className="coord-table-wrapper">
              <table className="coord-table" aria-label="Rooms and index ranges">
                <thead>
                  <tr>
                    <th scope="col">Room</th>
                    <th scope="col">Seats</th>
                    <th scope="col">Index range</th>
                    <th scope="col">Students</th>
                  </tr>
                </thead>
                <tbody>
                  {option.rooms.map((r) => (
                    <tr key={r.hallId}>
                      <td>{r.hallName}</td>
                      <td>{r.usableSeats}</td>
                      <td>{r.firstIndex ? `${r.firstIndex}–${r.lastIndex}` : '—'}</td>
                      <td>
                        {r.studentCount}
                        {r.studentCount < r.usableSeats && ` (${r.usableSeats - r.studentCount} spare)`}
                      </td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr className="exam-total">
                    <th scope="row" colSpan={4}>
                      {option.totalSeats} seats · {seated} students · {option.totalSeats - seated} spare
                    </th>
                  </tr>
                </tfoot>
              </table>
            </div>

            {found.missingIndexNumbers > 0 && (
              <p className="coord-warning-box" role="note">
                {found.missingIndexNumbers} {found.missingIndexNumbers === 1 ? 'student has' : 'students have'} no index
                number and {found.missingIndexNumbers === 1 ? 'is' : 'are'} not seated.
              </p>
            )}
            <p className="coord-muted">The batch, you and the hall managers are notified when you confirm.</p>

            <div className="coord-dialog-buttons">
              <button type="button" className="coord-button-primary" disabled={busy} onClick={() => void confirm()}>
                {busy ? 'Booking…' : moving ? 'Confirm move' : 'Confirm booking'}
              </button>
              <button type="button" className="coord-button" onClick={() => setStep(2)}>
                Back
              </button>
            </div>
          </div>
        )}
      </div>
    </Dialog>
  )
}
