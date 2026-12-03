import { describe, expect, it } from 'vitest'
import { addDays, hhmm, mondayOf, sriLankaToday, weekDates } from './studentDates'

describe('student date helpers', () => {
  it('finds the Monday of a week', () => {
    expect(mondayOf('2026-12-03')).toBe('2026-11-30') // Thursday
    expect(mondayOf('2026-11-30')).toBe('2026-11-30') // Monday
    expect(mondayOf('2026-12-06')).toBe('2026-11-30') // Sunday
  })

  it('adds days across months and years', () => {
    expect(addDays('2026-12-28', 7)).toBe('2027-01-04')
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28')
  })

  it('lists the 7 days of a week', () => {
    expect(weekDates('2026-11-30')).toEqual([
      '2026-11-30', '2026-12-01', '2026-12-02', '2026-12-03',
      '2026-12-04', '2026-12-05', '2026-12-06',
    ])
  })

  it('uses the Sri Lanka date for today', () => {
    // 20:00 UTC on 3 Dec is 01:30 on 4 Dec in Sri Lanka (UTC+05:30).
    expect(sriLankaToday(new Date('2026-12-03T20:00:00Z'))).toBe('2026-12-04')
  })

  it('shortens times', () => {
    expect(hhmm('08:15:00')).toBe('08:15')
  })
})
