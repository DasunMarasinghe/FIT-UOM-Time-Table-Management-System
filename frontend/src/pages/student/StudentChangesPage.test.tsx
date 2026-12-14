import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { MyClass } from '../../services/meService'
import { sriLankaToday, mondayOf } from './studentDates'

// Screen 26: Session Changes for students.

const student: User = { id: 's1', email: 's@uom.example', fullName: 'Nimali', roles: ['Student'] }

const cls = (overrides: Partial<MyClass> = {}): MyClass => ({
  occurrenceId: 'o1', date: mondayOf(sriLankaToday()), startTime: '08:15:00', endTime: '10:15:00',
  subjectCode: 'IN2101', subjectName: 'OOP', sessionType: 'LECTURE', source: 'TIMETABLE', batchId: 'b1',
  batchName: 'IT 2024 Batch', groupNumber: null, lecturerName: 'Dr. K', hallName: 'Hall 01', isOnline: false,
  status: 'SCHEDULED', changedRecently: false, change: null, ...overrides,
})

describe('Student Session Changes (screen 26)', () => {
  it('lists only the classes that changed', async () => {
    storeSession({ ...makeSession(), user: student })
    const monday = mondayOf(sriLankaToday())
    mockFetch(async (url) => {
      const { pathname } = new URL(url, 'http://localhost')
      if (pathname === '/api/auth/me') return jsonResponse(student)
      if (pathname === '/api/v1/me/timetable') {
        return jsonResponse({
          view: 'BATCH', weekStart: monday,
          days: [{
            date: monday,
            classes: [
              cls(),
              cls({
                occurrenceId: 'o2', subjectCode: 'IN2105', subjectName: 'DS', status: 'CANCELLED', changedRecently: true,
                change: { type: 'CANCEL', reason: 'Lecturer unwell', previousDate: monday, previousStartTime: '08:15:00', previousEndTime: '10:15:00', previousHallName: 'Hall 01', changedAt: `${monday}T01:00:00Z` },
              }),
            ],
          }],
          movedAway: [],
        })
      }
      return jsonResponse({}, 404)
    })
    renderApp('/student/changes')

    const list = await screen.findByRole('region', { name: 'Changes' })
    expect(within(list).getAllByRole('listitem')).toHaveLength(1)
    expect(within(list).getByText(/IN2105/)).toBeInTheDocument()
    expect(within(list).getByText('Cancelled: Lecturer unwell')).toBeInTheDocument()
  })

  it('says when nothing changed', async () => {
    storeSession({ ...makeSession(), user: student })
    mockFetch(async (url) => {
      const { pathname } = new URL(url, 'http://localhost')
      if (pathname === '/api/auth/me') return jsonResponse(student)
      return jsonResponse({ view: 'BATCH', weekStart: '2026-12-14', days: [], movedAway: [] })
    })
    renderApp('/student/changes')
    expect(await screen.findByText('No classes were changed this week.')).toBeInTheDocument()
  })
})
