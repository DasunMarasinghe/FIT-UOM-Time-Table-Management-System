// Screens 20 and 38 show availability as a morning and an afternoon per weekday, while the
// API keeps a list of windows. These helpers translate both ways.
//
// How the API reads windows (the clash check and lecturer suggestions agree):
// - an unavailable window blocks those times;
// - if a day has available windows, classes must fit inside one of them;
// - a day with no windows is open all day.
import type { AvailabilityWindow, Day } from '../../services/allocationService'

export const teachingDays: Day[] = ['MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY']

export const dayNames: Record<Day, string> = {
  MONDAY: 'Monday',
  TUESDAY: 'Tuesday',
  WEDNESDAY: 'Wednesday',
  THURSDAY: 'Thursday',
  FRIDAY: 'Friday',
  SATURDAY: 'Saturday',
  SUNDAY: 'Sunday',
}

export type Half = 'morning' | 'afternoon'

/** Teaching hours either side of lunch (12:30–13:15). */
export const halves: Record<Half, { label: string; start: string; end: string }> = {
  morning: { label: 'Morning', start: '08:15', end: '12:30' },
  afternoon: { label: 'Afternoon', start: '13:15', end: '19:30' },
}

const hm = (time: string) => time.slice(0, 5)
const toApi = (time: string) => (time.length === 5 ? `${time}:00` : time)
const overlaps = (w: AvailabilityWindow, half: Half) =>
  hm(w.startTime) < halves[half].end && halves[half].start < hm(w.endTime)
const clip = (w: AvailabilityWindow, half: Half) => ({
  start: hm(w.startTime) > halves[half].start ? hm(w.startTime) : halves[half].start,
  end: hm(w.endTime) < halves[half].end ? hm(w.endTime) : halves[half].end,
})
const range = (r: { start: string; end: string }) => `${r.start}–${r.end}`

export const windowsOn = (windows: AvailabilityWindow[], day: Day) =>
  windows.filter((w) => w.dayOfWeek === day)

/** What one half of a day looks like, e.g. "08:15–12:00", "Unavailable" or "Any time". */
export function describeHalf(dayWindows: AvailabilityWindow[], half: Half): string {
  const blocked = dayWindows.filter((w) => !w.available && overlaps(w, half))
  if (blocked.length > 0) {
    const whole = blocked.some((w) => {
      const r = clip(w, half)
      return r.start === halves[half].start && r.end === halves[half].end
    })
    return whole ? 'Unavailable' : `Unavailable ${blocked.map((w) => range(clip(w, half))).join(', ')}`
  }

  const open = dayWindows.filter((w) => w.available && overlaps(w, half))
  if (open.length > 0) return open.map((w) => range(clip(w, half))).join(', ')

  // Open windows elsewhere in the day mean this half is closed.
  return dayWindows.some((w) => w.available) ? 'Unavailable' : 'Any time'
}

export interface DaySummary {
  day: Day
  morning: string
  afternoon: string
  /** The reasons given for the day's windows. */
  notes: string
  /** False when any part of the teaching day is blocked. */
  fullyAvailable: boolean
}

export function summariseDay(windows: AvailabilityWindow[], day: Day): DaySummary {
  const dayWindows = windowsOn(windows, day)
  const morning = describeHalf(dayWindows, 'morning')
  const afternoon = describeHalf(dayWindows, 'afternoon')
  const notes = [...new Set(dayWindows.map((w) => w.reason?.trim()).filter(Boolean))].join('; ')
  const fullHalf = (text: string, half: Half) =>
    text === 'Any time' || text === range(halves[half])
  return {
    day,
    morning,
    afternoon,
    notes,
    fullyAvailable: fullHalf(morning, 'morning') && fullHalf(afternoon, 'afternoon'),
  }
}

// ---------- editing one day (screen 20) ----------

/** "any": no limit; "only": available only between the times; "off": unavailable. */
export type HalfMode = 'any' | 'only' | 'off'

export interface HalfEdit {
  mode: HalfMode
  start: string
  end: string
}

export interface DayEdit {
  day: Day
  morning: HalfEdit
  afternoon: HalfEdit
  reason: string
}

function halfEdit(dayWindows: AvailabilityWindow[], half: Half): HalfEdit {
  const blocked = dayWindows.find((w) => !w.available && overlaps(w, half))
  if (blocked) return { mode: 'off', ...halves[half] }

  const open = dayWindows.find((w) => w.available && overlaps(w, half))
  if (open) {
    const r = clip(open, half)
    const whole = r.start === halves[half].start && r.end === halves[half].end
    return whole ? { mode: 'any', ...halves[half] } : { mode: 'only', ...r }
  }

  return dayWindows.some((w) => w.available)
    ? { mode: 'off', ...halves[half] }
    : { mode: 'any', ...halves[half] }
}

/** The form's starting values for one day. */
export function dayEdit(windows: AvailabilityWindow[], day: Day): DayEdit {
  const dayWindows = windowsOn(windows, day)
  return {
    day,
    morning: halfEdit(dayWindows, 'morning'),
    afternoon: halfEdit(dayWindows, 'afternoon'),
    reason: [...new Set(dayWindows.map((w) => w.reason?.trim()).filter(Boolean))].join('; '),
  }
}

/**
 * The whole week's windows with one day replaced by the form's values. When either half is
 * limited to some times, an "any" half is saved as an open window too: otherwise the API
 * would treat it as closed.
 */
export function replaceDay(windows: AvailabilityWindow[], edit: DayEdit): AvailabilityWindow[] {
  const reason = edit.reason.trim() || null
  const limited = edit.morning.mode === 'only' || edit.afternoon.mode === 'only'
  const day: AvailabilityWindow[] = []

  for (const half of ['morning', 'afternoon'] as const) {
    const h = edit[half]
    if (h.mode === 'off') {
      day.push({
        dayOfWeek: edit.day,
        startTime: toApi(halves[half].start),
        endTime: toApi(halves[half].end),
        available: false,
        reason,
      })
    } else if (h.mode === 'only') {
      day.push({
        dayOfWeek: edit.day,
        startTime: toApi(h.start),
        endTime: toApi(h.end),
        available: true,
        reason,
      })
    } else if (limited) {
      day.push({
        dayOfWeek: edit.day,
        startTime: toApi(halves[half].start),
        endTime: toApi(halves[half].end),
        available: true,
        reason: null,
      })
    }
  }

  const others = windows
    .filter((w) => w.dayOfWeek !== edit.day)
    .map(({ dayOfWeek, startTime, endTime, available, reason }) => ({
      dayOfWeek,
      startTime,
      endTime,
      available,
      reason,
    }))
  return [...others, ...day]
}
