import { useEffect, useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError } from '../../services/apiClient'
import { listAllocations, listClasses } from '../../services/allocationService'
import type { ClassOccurrence } from '../../services/allocationService'
import { submitClassRequest } from '../../services/requestsService'
import type { RequestType } from '../../services/requestsService'
import { listHalls, listOfferings } from '../../services/timetableService'
import type { Hall, Offering, Semester } from '../../services/timetableService'
import Dialog from '../../components/common/Dialog'
import Field from '../../components/common/Field'
import { addDays, hhmm, shortDate, sriLankaToday } from '../student/studentDates'
import { shortTypeLabels, typeLabels } from './requestText'
import { MAX_COUNT, REASON_MAX_LENGTH } from '../../constants/limits'

interface RequestFormDialogProps {
  token: string
  /** A lecturer asks for any type on their own subjects; a representative asks for revision classes for their batch. */
  who: { kind: 'lecturer'; lecturerId: string } | { kind: 'rep'; batchName: string }
  semester: Semester
  onDone: (message: string) => void
  onClose: () => void
}

interface Lists {
  offerings: Offering[]
  halls: Hall[]
}

type FormErrors = Partial<Record<'type' | 'offering' | 'date' | 'startTime' | 'endTime' | 'hall' | 'purpose' | 'replaces' | 'form', string>>

const withSeconds = (time: string) => (time.length === 5 ? `${time}:00` : time)

/** Figma 21 and 27: "+ Request Class" and "+ Request Revision". */
export default function RequestFormDialog({ token, who, semester, onDone, onClose }: RequestFormDialogProps) {
  const types: RequestType[] = who.kind === 'rep' ? ['REVISION'] : ['EXTRA', 'MAKEUP', 'REVISION']
  const [lists, setLists] = useState<Lists | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [type, setType] = useState<RequestType>(types[0])
  const [offeringId, setOfferingId] = useState('')
  const [date, setDate] = useState('')
  const [startTime, setStartTime] = useState('')
  const [endTime, setEndTime] = useState('')
  const [hallId, setHallId] = useState('')
  const [isOnline, setIsOnline] = useState(false)
  const [participants, setParticipants] = useState('')
  const [purpose, setPurpose] = useState('')
  const [replacesId, setReplacesId] = useState('')
  const [cancelled, setCancelled] = useState<{ key: string; classes: ClassOccurrence[] } | null>(null)
  const [errors, setErrors] = useState<FormErrors>({})
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let stopped = false
    async function load() {
      const [offerings, halls] = await Promise.all([listOfferings(token, semester.id), listHalls(token)])
      if (who.kind === 'lecturer') {
        const allocated = await listAllocations(token, { lecturerId: who.lecturerId, semesterId: semester.id })
        const ids = new Set(allocated.map((a) => a.offeringId))
        return { offerings: offerings.filter((o) => ids.has(o.id)), halls }
      }
      return { offerings: offerings.filter((o) => o.batchName === who.batchName), halls }
    }
    load()
      .then((found) => {
        if (stopped) return
        setLists(found)
        setOfferingId(found.offerings[0]?.id ?? '')
        setHallId(found.halls[0]?.id ?? '')
      })
      .catch((e: Error) => {
        if (!stopped) setLoadError(e.message)
      })
    return () => {
      stopped = true
    }
    // The person and the semester do not change while the dialog is open.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token, semester.id])

  const offering = lists?.offerings.find((o) => o.id === offeringId)

  // A makeup class replaces a cancelled one: list this subject's cancelled classes of the last 60 days.
  const cancelledKey = type === 'MAKEUP' && offering ? offering.id : ''
  useEffect(() => {
    if (!cancelledKey || !offering) return
    let stopped = false
    const today = sriLankaToday()
    const to = today < semester.endDate ? today : semester.endDate
    const from = addDays(to, -60) > semester.startDate ? addDays(to, -60) : semester.startDate
    listClasses(token, from, to, semester.id)
      .then((found) => {
        if (stopped) return
        const classes = found.filter(
          (c) => c.status === 'CANCELLED' && c.subjectCode === offering.subjectCode && c.batchName === offering.batchName,
        )
        setCancelled({ key: cancelledKey, classes })
        setReplacesId(classes[0]?.id ?? '')
      })
      .catch((e: Error) => {
        if (!stopped) setLoadError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, semester, offering, cancelledKey])

  const cancelledClasses = useMemo(
    () => (cancelled?.key === cancelledKey ? cancelled.classes : null),
    [cancelled, cancelledKey],
  )

  async function submit(event: FormEvent) {
    event.preventDefault()
    const found: FormErrors = {
      offering: offering ? undefined : 'Choose a subject.',
      date: date ? undefined : 'Choose a date.',
      startTime: startTime ? undefined : 'Choose a start time.',
      endTime: endTime ? undefined : 'Choose an end time.',
      hall: hallId ? undefined : 'Choose a hall.',
      purpose: purpose.trim() ? undefined : 'Say what the class is for.',
      replaces: type === 'MAKEUP' && !replacesId ? 'Choose the cancelled class this replaces.' : undefined,
    }
    setErrors(found)
    if (Object.values(found).some(Boolean)) return

    setBusy(true)
    try {
      const result = await submitClassRequest(token, {
        type,
        offeringId,
        hallId,
        date,
        startTime: withSeconds(startTime),
        endTime: withSeconds(endTime),
        purpose: purpose.trim(),
        isOnline,
        ...(participants ? { participants: Number(participants) } : {}),
        ...(type === 'MAKEUP' ? { replacesOccurrenceId: replacesId } : {}),
      })
      const warnings = result.check?.warnings.map((w) => w.message) ?? []
      onDone(
        `Your ${shortTypeLabels[type].toLowerCase()} class request for ${result.request.subjectCode} on ` +
          `${shortDate(result.request.date)} was sent to the coordinator.` +
          (warnings.length ? ` Note: ${warnings.join(' ')}` : ''),
      )
    } catch (e) {
      setBusy(false)
      if (e instanceof ApiError) {
        const field = (name: string) => e.fieldError(name)
        const mapped: FormErrors = {
          date: field('date'),
          startTime: field('startTime'),
          endTime: field('endTime'),
          purpose: field('purpose'),
          hall: field('hallId'),
          offering: field('offeringId'),
          replaces: field('replacesOccurrenceId'),
        }
        setErrors(Object.values(mapped).some(Boolean) ? mapped : { form: e.message })
      } else {
        setErrors({ form: (e as Error).message })
      }
    }
  }

  const title = who.kind === 'rep' ? 'Request revision' : 'Request class'
  const noSubjects = lists !== null && lists.offerings.length === 0

  return (
    <Dialog
      title={title}
      description="The coordinator reviews the request. If the time is still free at approval, the class is added to the timetable."
      onClose={onClose}
    >
      <form onSubmit={(e) => void submit(e)} noValidate aria-label={title}>
        {(errors.form || loadError) && (
          <p role="alert" className="coord-error">
            {errors.form ?? loadError}
          </p>
        )}
        {!lists && !loadError && <p role="status">Loading…</p>}
        {noSubjects && (
          <p className="coord-muted">
            {who.kind === 'lecturer'
              ? 'You have no subjects allocated in this semester yet.'
              : 'Your batch has no subjects in this semester yet.'}
          </p>
        )}

        {lists && !noSubjects && (
          <>
            <Field required label="Type" error={errors.type}>
              {(input) => (
                <select
                  {...input}
                  value={type}
                  disabled={types.length === 1}
                  onChange={(e) => setType(e.target.value as RequestType)}
                >
                  {types.map((t) => (
                    <option key={t} value={t}>
                      {typeLabels[t]}
                    </option>
                  ))}
                </select>
              )}
            </Field>

            <Field required label="Subject" error={errors.offering}>
              {(input) => (
                <select {...input} value={offeringId} onChange={(e) => setOfferingId(e.target.value)}>
                  {lists.offerings.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.subjectCode} · {o.subjectName} · {o.batchName}
                    </option>
                  ))}
                </select>
              )}
            </Field>

            {type === 'MAKEUP' && (
              <Field required label="Replaces cancelled class" error={errors.replaces}>
                {(input) => (
                  <select {...input} value={replacesId} onChange={(e) => setReplacesId(e.target.value)}>
                    {!cancelledClasses && <option value="">Loading…</option>}
                    {cancelledClasses?.length === 0 && <option value="">No cancelled class in the last 60 days</option>}
                    {cancelledClasses?.map((c) => (
                      <option key={c.id} value={c.id}>
                        {shortDate(c.date)}, {hhmm(c.startTime)}–{hhmm(c.endTime)}
                      </option>
                    ))}
                  </select>
                )}
              </Field>
            )}

            <Field required label="Date" error={errors.date}>
              {(input) => (
                <input
                  {...input}
                  type="date"
                  min={semester.startDate}
                  max={semester.endDate}
                  value={date}
                  onChange={(e) => setDate(e.target.value)}
                />
              )}
            </Field>
            <Field required label="Start time" error={errors.startTime}>
              {(input) => <input {...input} type="time" value={startTime} onChange={(e) => setStartTime(e.target.value)} />}
            </Field>
            <Field required label="End time" error={errors.endTime}>
              {(input) => <input {...input} type="time" value={endTime} onChange={(e) => setEndTime(e.target.value)} />}
            </Field>

            <Field required label="Hall" error={errors.hall}>
              {(input) => (
                <select {...input} value={hallId} onChange={(e) => setHallId(e.target.value)}>
                  {lists.halls.map((h) => (
                    <option key={h.id} value={h.id}>
                      {h.name} · {h.capacity} seats
                    </option>
                  ))}
                </select>
              )}
            </Field>

            <label className="coord-field coord-field-check">
              <input type="checkbox" checked={isOnline} onChange={(e) => setIsOnline(e.target.checked)} />
              <span>Held online</span>
            </label>

            <Field label="Expected students (optional)">
              {(input) => (
                <input
                  {...input}
                  type="number"
                  min={1}
                  max={MAX_COUNT}
                  value={participants}
                  onChange={(e) => setParticipants(e.target.value)}
                />
              )}
            </Field>

            <Field required label="Purpose" error={errors.purpose}>
              {(input) => (
                <input
                  {...input}
                  maxLength={REASON_MAX_LENGTH}
                  placeholder="Revision before the mid-semester test"
                  value={purpose}
                  onChange={(e) => setPurpose(e.target.value)}
                />
              )}
            </Field>
          </>
        )}

        <div className="coord-dialog-buttons">
          <button type="submit" className="coord-button-primary" disabled={busy || !lists || noSubjects}>
            Send request
          </button>
          <button type="button" className="coord-button" onClick={onClose}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  )
}
