import type { CSSProperties } from 'react'
import type { MyClass } from '../../services/meService'
import { changeText, classTime, statusLabel } from '../lecturer/classText'
import { longDay, shortDate } from '../student/studentDates'

/** Height of one hour on the grid, in pixels. */
const HOUR_PX = 64

interface TimetableGridProps {
  /** The days to show (usually Monday to Friday), each with its classes. */
  days: { date: string; classes: MyClass[] }[]
  /** The small line under the subject, e.g. "Lecture · IT 2024 Batch · Hall 01". */
  detail: (c: MyClass) => string
}

const minutes = (time: string) => Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5))
const hourLabel = (h: number) => `${String(h).padStart(2, '0')}:00`

/**
 * Screens 19 and 25: a week as a time grid, hours down the side and days across.
 * Each class is drawn from its start to its end; classes at the same time sit side by side.
 */
export default function TimetableGrid({ days, detail }: TimetableGridProps) {
  const all = days.flatMap((d) => d.classes)
  // 08:00-17:00 at least, stretched to fit early or late classes.
  const firstHour = Math.min(8, ...all.map((c) => Math.floor(minutes(c.startTime) / 60)))
  const lastHour = Math.max(17, ...all.map((c) => Math.ceil(minutes(c.endTime) / 60)))
  const hours = Array.from({ length: lastHour - firstHour }, (_, i) => firstHour + i)
  const height = hours.length * HOUR_PX

  return (
    <div className="tt-scroll">
      <div
        className="tt-grid"
        style={{ gridTemplateColumns: `96px repeat(${days.length}, minmax(140px, 1fr))` }}
      >
        <div className="tt-column" aria-hidden="true">
          <div className="tt-head">Time</div>
          <div className="tt-body" style={{ height }}>
            {hours.map((h, i) => (
              <span key={h} className="tt-hour-label" style={{ top: i * HOUR_PX }}>
                {hourLabel(h)}–{hourLabel(h + 1)}
              </span>
            ))}
          </div>
        </div>

        {days.map((day) => (
          <section key={day.date} className="tt-column" aria-label={longDay(day.date)}>
            <h3 className="tt-head">
              {longDay(day.date).split(/[\s,]/)[0]}
              <span>{shortDate(day.date)}</span>
            </h3>
            <div className="tt-body" style={{ height }}>
              {hours.map((h, i) => (
                <div key={h} className="tt-slot" style={{ top: i * HOUR_PX }} />
              ))}
              {placeSideBySide(day.classes).map(({ c, lane, lanes }) => (
                <ClassBlock
                  key={c.occurrenceId}
                  c={c}
                  detail={detail(c)}
                  style={{
                    top: ((minutes(c.startTime) - firstHour * 60) / 60) * HOUR_PX,
                    height: ((minutes(c.endTime) - minutes(c.startTime)) / 60) * HOUR_PX - 4,
                    left: `calc(${(lane / lanes) * 100}% + 2px)`,
                    width: `calc(${100 / lanes}% - 4px)`,
                  }}
                />
              ))}
            </div>
          </section>
        ))}
      </div>
    </div>
  )
}

function ClassBlock({ c, detail, style }: { c: MyClass; detail: string; style: CSSProperties }) {
  const cancelled = c.status === 'CANCELLED'
  const change = changeText(c)
  const exam = c.source === 'EXAM'
  const type = exam
    ? ' tt-class-exam'
    : c.sessionType === 'LAB'
      ? ' tt-class-lab'
      : c.sessionType === 'TUTORIAL'
        ? ' tt-class-tutorial'
        : ''
  const label = [`${c.subjectCode} · ${c.subjectName}`, classTime(c), detail]
  if (exam) label.push('CA exam')
  if (c.status !== 'SCHEDULED') label.push(statusLabel(c))
  if (change) label.push(change)

  return (
    <article
      className={`tt-class${type}${cancelled ? ' tt-class-cancelled' : ''}`}
      style={style}
      title={label.join('\n')}
    >
      <p className="tt-class-title">
        {c.subjectCode} · {c.subjectName}
      </p>
      <p>{detail}</p>
      <p>
        {classTime(c)}
        {c.status !== 'SCHEDULED' && <span className="tt-class-status"> · {statusLabel(c)}</span>}
        {exam
          ? ' · CA exam'
          : c.source !== 'TIMETABLE' && ` · ${c.source.charAt(0)}${c.source.slice(1).toLowerCase()} class`}
      </p>
      {change && <p className="tt-class-change">{change}</p>}
    </article>
  )
}

/** Gives overlapping classes their own lane so none hides another. */
function placeSideBySide(classes: MyClass[]) {
  const sorted = [...classes].sort((a, b) => a.startTime.localeCompare(b.startTime))
  const laneEnds: string[] = []
  const placed = sorted.map((c) => {
    let lane = laneEnds.findIndex((end) => end <= c.startTime)
    if (lane === -1) lane = laneEnds.push(c.endTime) - 1
    else laneEnds[lane] = c.endTime
    return { c, lane }
  })
  const lanes = Math.max(1, laneEnds.length)
  return placed.map((p) => ({ ...p, lanes }))
}
