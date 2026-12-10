import { useEffect, useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'
import { fetchProfile } from '../../services/meService'
import {
  TimetableApiError,
  findFreeSlots,
  listAllocations,
  listEquipment,
  listLecturerAllocations,
  listOfferings,
} from '../../services/timetableService'
import type { Allocation, Equipment, FreeSlot, SessionType } from '../../services/timetableService'
import SemesterPicker from '../coordinator/SemesterPicker'
import { useSemesters } from '../reports/useSemesters'
import { hhmm, shortDate } from '../student/studentDates'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

/** An offering the search can be for: a subject taught to a batch this semester. */
interface OfferingOption {
  id: string
  label: string
  batchId: string | null
}

const durations: Record<SessionType, number[]> = {
  LECTURE: [60, 120],
  LAB: [60, 90, 120, 180],
  TUTORIAL: [60, 90, 120],
}

const dayNames: Record<string, string> = {
  MONDAY: 'Monday',
  TUESDAY: 'Tuesday',
  WEDNESDAY: 'Wednesday',
  THURSDAY: 'Thursday',
  FRIDAY: 'Friday',
}

type Results =
  | { status: 'idle' }
  | { status: 'searching' }
  | { status: 'error'; message: string }
  | { status: 'done'; slots: FreeSlot[]; once: boolean }

/**
 * Screen 06: finds times when the batch, the lecturer and a suitable hall are all free.
 * Coordinators and admins search for any allocated lecturer; lecturers search for themselves.
 */
export default function FreeSlotFinderPage() {
  const { token, user } = useAuth()
  const navigate = useNavigate()
  const isEditor = hasRole(user, Roles.Coordinator) || hasRole(user, Roles.Admin)
  const { semesters, error: semestersError } = useSemesters(token)

  const [semesterId, setSemesterId] = useState('')
  const [myLecturerId, setMyLecturerId] = useState<string | null | undefined>(undefined)
  const [offerings, setOfferings] = useState<{ key: string; items: OfferingOption[] } | null>(null)
  const [offeringId, setOfferingId] = useState('')
  const [lecturers, setLecturers] = useState<{ key: string; items: Allocation[] } | null>(null)
  const [lecturerId, setLecturerId] = useState('')
  const [equipment, setEquipment] = useState<Equipment[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)

  const [sessionType, setSessionType] = useState<SessionType>('LECTURE')
  const [minutes, setMinutes] = useState(120)
  const [group, setGroup] = useState('')
  const [when, setWhen] = useState<'WEEKLY' | 'ONCE'>('WEEKLY')
  const [date, setDate] = useState('')
  const [earliest, setEarliest] = useState('')
  const [latest, setLatest] = useState('')
  const [wanted, setWanted] = useState<string[]>([])
  const [results, setResults] = useState<Results>({ status: 'idle' })

  const semester = semesterId || semesters?.[0]?.id || ''

  // Lecturers search for themselves: find their lecturer record.
  useEffect(() => {
    if (!token || isEditor) return
    let cancelled = false
    fetchProfile(token)
      .then((p) => {
        if (!cancelled) setMyLecturerId(p.lecturerId)
      })
      .catch((e: Error) => {
        if (!cancelled) setLoadError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, isEditor])

  useEffect(() => {
    if (!token) return
    let cancelled = false
    listEquipment(token)
      .then((items) => {
        if (!cancelled) setEquipment(items)
      })
      .catch(() => {
        // The equipment filter is optional: search without it.
      })
    return () => {
      cancelled = true
    }
  }, [token])

  // The offerings to choose from.
  useEffect(() => {
    if (!token || !semester) return
    if (!isEditor && !myLecturerId) return
    let cancelled = false

    const load: Promise<OfferingOption[]> = isEditor
      ? listOfferings(token, semester).then((items) =>
          items.map((o) => ({ id: o.id, label: `${o.subjectCode} · ${o.subjectName} · ${o.batchName}`, batchId: o.batchId })),
        )
      : listLecturerAllocations(token, myLecturerId!, semester).then((items) => [
          ...new Map(
            items.map((a) => [
              a.offeringId,
              { id: a.offeringId, label: `${a.subjectCode} · ${a.subjectName} · ${a.batchName}`, batchId: null },
            ]),
          ).values(),
        ])

    load
      .then((items) => {
        if (!cancelled) setOfferings({ key: semester, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setLoadError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, semester, isEditor, myLecturerId])

  // Coordinators choose one of the offering's allocated lecturers.
  useEffect(() => {
    if (!token || !isEditor || !offeringId) return
    let cancelled = false
    listAllocations(token, offeringId)
      .then((items) => {
        if (!cancelled) setLecturers({ key: offeringId, items })
      })
      .catch((e: Error) => {
        if (!cancelled) setLoadError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token, isEditor, offeringId])

  const offeringItems = useMemo(
    () => (offerings?.key === semester ? offerings.items : null),
    [offerings, semester],
  )
  const lecturerItems = lecturers?.key === offeringId ? lecturers.items : null
  const chosenLecturer = isEditor ? lecturerId || lecturerItems?.[0]?.lecturerId || '' : (myLecturerId ?? '')
  const chosenOffering = offeringItems?.find((o) => o.id === offeringId)

  function changeType(type: SessionType) {
    setSessionType(type)
    if (!durations[type].includes(minutes)) setMinutes(durations[type][durations[type].length - 1])
  }

  async function search(event: FormEvent) {
    event.preventDefault()
    if (!token || !offeringId || !chosenLecturer) return
    if (when === 'ONCE' && !date) {
      setResults({ status: 'error', message: 'Choose the date to search.' })
      return
    }

    setResults({ status: 'searching' })
    try {
      const slots = await findFreeSlots(token, {
        offeringId,
        lecturerId: chosenLecturer,
        minutes,
        sessionType,
        groupNumber: sessionType !== 'LECTURE' && group ? Number(group) : null,
        isOnline: false,
        limit: 10,
        recurrence: when,
        ...(when === 'ONCE' ? { from: date, to: date } : {}),
        earliestStart: earliest || undefined,
        latestEnd: latest || undefined,
        equipment: wanted,
      })
      setResults({ status: 'done', slots, once: when === 'ONCE' })
    } catch (e) {
      // Show the API's reasons (e.g. a backwards time window), not just "check the fields".
      const reasons = e instanceof TimetableApiError ? Object.values(e.fieldErrors).flat() : []
      setResults({ status: 'error', message: reasons.length > 0 ? reasons.join(' ') : (e as Error).message })
    }
  }

  const notLinked = !isEditor && myLecturerId === null

  return (
    <>
      <PageHeader
        title="Free Slot Finder"
        subtitle="Find a suitable time and hall for your batch, lecturer and equipment needs"
      />

      <div className="page-body coord-page">
        {(semestersError || loadError) && (
          <p role="alert" className="coord-error">
            {semestersError ?? loadError}
          </p>
        )}

        {notLinked && (
          <section className="coord-card">
            <p className="coord-muted">
              Your account is not linked to a lecturer record yet, so there is nothing to search
              for. Please contact the administrator.
            </p>
          </section>
        )}

        {!notLinked && semesters && (
          <form className="coord-card coord-form" onSubmit={search} aria-label="Find free slots">
            <h2 className="coord-card-title">Find available halls and time slots</h2>

            <div className="coord-form-grid">
              <SemesterPicker
                semesters={semesters}
                value={semester}
                onChange={(id) => {
                  setSemesterId(id)
                  setOfferingId('')
                  setLecturerId('')
                  setResults({ status: 'idle' })
                }}
              />

              <label className="coord-field">
                <span>Subject and batch</span>
                <select
                  value={offeringId}
                  onChange={(e) => {
                    setOfferingId(e.target.value)
                    setLecturerId('')
                    setResults({ status: 'idle' })
                  }}
                  required
                  disabled={!offeringItems}
                >
                  <option value="">{offeringItems ? 'Choose…' : 'Loading…'}</option>
                  {offeringItems?.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.label}
                    </option>
                  ))}
                </select>
              </label>

              {isEditor && (
                <label className="coord-field">
                  <span>Lecturer</span>
                  <select
                    value={chosenLecturer}
                    onChange={(e) => setLecturerId(e.target.value)}
                    disabled={!offeringId || !lecturerItems}
                    required
                  >
                    {!offeringId && <option value="">Choose a subject first</option>}
                    {offeringId && lecturerItems?.length === 0 && <option value="">No lecturer allocated</option>}
                    {lecturerItems?.map((a) => (
                      <option key={a.lecturerId} value={a.lecturerId}>
                        {a.lecturerName}
                      </option>
                    ))}
                  </select>
                </label>
              )}

              <label className="coord-field">
                <span>Class type</span>
                <select value={sessionType} onChange={(e) => changeType(e.target.value as SessionType)}>
                  <option value="LECTURE">Lecture</option>
                  <option value="LAB">Lab</option>
                  <option value="TUTORIAL">Tutorial</option>
                </select>
              </label>

              <label className="coord-field">
                <span>Duration</span>
                <select value={minutes} onChange={(e) => setMinutes(Number(e.target.value))}>
                  {durations[sessionType].map((m) => (
                    <option key={m} value={m}>
                      {m % 60 === 0 ? `${m / 60} hour${m === 60 ? '' : 's'}` : `${m / 60} hours`}
                    </option>
                  ))}
                </select>
              </label>

              {sessionType !== 'LECTURE' && (
                <label className="coord-field">
                  <span>Group (optional)</span>
                  <select value={group} onChange={(e) => setGroup(e.target.value)}>
                    <option value="">Whole batch</option>
                    {[1, 2, 3, 4, 5, 6].map((g) => (
                      <option key={g} value={g}>
                        G{g}
                      </option>
                    ))}
                  </select>
                </label>
              )}

              <label className="coord-field">
                <span>When</span>
                <select value={when} onChange={(e) => setWhen(e.target.value as 'WEEKLY' | 'ONCE')}>
                  <option value="WEEKLY">Every week</option>
                  <option value="ONCE">One date</option>
                </select>
              </label>

              {when === 'ONCE' && (
                <label className="coord-field">
                  <span>Date</span>
                  <input type="date" value={date} onChange={(e) => setDate(e.target.value)} required />
                </label>
              )}

              <label className="coord-field">
                <span>Earliest start (optional)</span>
                <input type="time" step={900} value={earliest} onChange={(e) => setEarliest(e.target.value)} />
              </label>

              <label className="coord-field">
                <span>Latest end (optional)</span>
                <input type="time" step={900} value={latest} onChange={(e) => setLatest(e.target.value)} />
              </label>
            </div>

            {equipment.length > 0 && (
              <fieldset className="checkbox-group">
                <legend>Equipment needed</legend>
                {equipment.map((e) => (
                  <label key={e.id}>
                    <input
                      type="checkbox"
                      checked={wanted.includes(e.id)}
                      onChange={(ev) =>
                        setWanted(ev.target.checked ? [...wanted, e.id] : wanted.filter((id) => id !== e.id))
                      }
                    />
                    {e.name}
                  </label>
                ))}
              </fieldset>
            )}

            <p className="coord-muted">Checks batch, lecturer and hall availability, capacity and equipment.</p>

            <div className="coord-actions">
              <button
                type="submit"
                className="coord-button-primary"
                disabled={!offeringId || !chosenLecturer || results.status === 'searching'}
              >
                {results.status === 'searching' ? 'Searching…' : 'Find free slots'}
              </button>
            </div>
          </form>
        )}

        {results.status === 'error' && (
          <p role="alert" className="coord-error">
            {results.message}
          </p>
        )}

        {results.status === 'done' && (
          <section className="coord-card" aria-labelledby="slots-title">
            <h2 id="slots-title" className="coord-card-title page-section-head">
              {results.slots.length === 1 ? '1 matching slot' : `${results.slots.length} matching slots`}
            </h2>

            {results.slots.length === 0 ? (
              <p className="coord-muted">
                No free time fits. Try another duration, a wider time window or less equipment.
              </p>
            ) : (
              <div className="coord-table-wrapper">
                <table className="coord-table" aria-label="Matching slots">
                  <thead>
                    <tr>
                      <th scope="col">Date / Time</th>
                      <th scope="col">Hall</th>
                      <th scope="col">Capacity</th>
                      <th scope="col">Equipment</th>
                      <th scope="col">Availability</th>
                      {isEditor && <th scope="col">Action</th>}
                    </tr>
                  </thead>
                  <tbody>
                    {results.slots.map((s) => (
                      <tr key={`${s.dayOfWeek}-${s.startTime}-${s.firstDate}`}>
                        <td>
                          {results.once
                            ? shortDate(s.firstDate)
                            : `${dayNames[s.dayOfWeek] ?? s.dayOfWeek}s from ${shortDate(s.firstDate)} (${s.dateCount} weeks)`}
                          <br />
                          <strong>
                            {hhmm(s.startTime)}–{hhmm(s.endTime)}
                          </strong>
                        </td>
                        <td>{s.hallName}</td>
                        <td>
                          {s.hallCapacity} seats
                          <br />
                          <span className="coord-muted">
                            {s.spareSeats >= 0 ? `${s.spareSeats} spare` : `${-s.spareSeats} too few`}
                          </span>
                        </td>
                        <td>{s.hallEquipment.length > 0 ? s.hallEquipment.join(', ') : '—'}</td>
                        <td>
                          <span className="slot-available">Available</span>
                          <br />
                          <span className="coord-muted" title={`Fit score ${s.score} of 100`}>
                            {s.reasons.length > 0 ? s.reasons.join(' · ') : `Fit ${s.score}/100`}
                          </span>
                        </td>
                        {isEditor && (
                          <td>
                            <button
                              type="button"
                              className="link-button"
                              onClick={() =>
                                navigate(
                                  `/coordinator/timetable?${new URLSearchParams({
                                    semesterId: semester,
                                    ...(chosenOffering?.batchId ? { batchId: chosenOffering.batchId } : {}),
                                    offeringId,
                                  })}`,
                                )
                              }
                            >
                              Select slot
                            </button>
                          </td>
                        )}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}

            <p className="page-note" style={{ marginTop: 12 }}>
              Availability is checked again before saving. A free-slot result is a suggestion:
              every class must pass the clash checks when it is scheduled.
            </p>
          </section>
        )}
      </div>
    </>
  )
}
