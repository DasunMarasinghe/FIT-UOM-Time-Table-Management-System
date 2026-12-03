// Date helpers for student pages. Class dates and times come from the API in
// Sri Lanka time, so "today" is worked out in Sri Lanka time too.

const SRI_LANKA = 'Asia/Colombo'

/** Today's date in Sri Lanka as "YYYY-MM-DD". */
export function sriLankaToday(now = new Date()): string {
  // en-CA formats dates as YYYY-MM-DD.
  return new Intl.DateTimeFormat('en-CA', { timeZone: SRI_LANKA }).format(now)
}

/** The current time in Sri Lanka as "HH:MM:SS". */
export function sriLankaTimeNow(now = new Date()): string {
  return new Intl.DateTimeFormat('en-GB', {
    timeZone: SRI_LANKA,
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  }).format(now)
}

function parse(date: string) {
  const [y, m, d] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d))
}

function format(date: Date) {
  return date.toISOString().slice(0, 10)
}

export function addDays(date: string, days: number): string {
  const d = parse(date)
  d.setUTCDate(d.getUTCDate() + days)
  return format(d)
}

/** The Monday of the week that contains the date. */
export function mondayOf(date: string): string {
  const day = parse(date).getUTCDay() // 0 = Sunday
  return addDays(date, day === 0 ? -6 : 1 - day)
}

/** The 7 dates Monday..Sunday starting at a Monday. */
export function weekDates(monday: string): string[] {
  return Array.from({ length: 7 }, (_, i) => addDays(monday, i))
}

/** "Monday, 7 December" */
export function longDay(date: string): string {
  return parse(date).toLocaleDateString('en-GB', {
    timeZone: 'UTC',
    weekday: 'long',
    day: 'numeric',
    month: 'long',
  })
}

/** "7 Dec 2026" */
export function shortDate(date: string): string {
  return parse(date).toLocaleDateString('en-GB', {
    timeZone: 'UTC',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  })
}

/** "08:15:00" -> "08:15" */
export function hhmm(time: string): string {
  return time.slice(0, 5)
}
