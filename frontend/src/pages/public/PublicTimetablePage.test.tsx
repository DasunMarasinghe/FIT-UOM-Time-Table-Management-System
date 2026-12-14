import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockFetch, renderApp } from '../../test/helpers'

// Screen 33: the public timetable needs no sign-in.

const cls = (overrides = {}) => ({
  startTime: '08:15:00', endTime: '10:15:00', subjectCode: 'IN2101', subjectName: 'OOP',
  sessionType: 'LECTURE', batchName: 'IT 2024 Batch', groupNumber: null, hallName: 'Hall 01',
  isOnline: false, status: 'SCHEDULED', ...overrides,
})

describe('Public timetable (screen 33)', () => {
  it('shows the day without signing in and filters by batch', async () => {
    const fetchMock = mockFetch(async (url) => {
      const { pathname, searchParams } = new URL(url, 'http://localhost')
      if (pathname !== '/api/v1/public/timetable') return jsonResponse({}, 404)
      return jsonResponse({
        date: searchParams.get('date'),
        updatedAt: '2026-12-14T03:00:00Z',
        classes: [
          cls(),
          cls({ subjectCode: 'IN2105', subjectName: 'DS', batchName: 'IT 2025 Batch', status: 'CANCELLED', sessionType: 'LAB', groupNumber: 2 }),
        ],
      })
    })
    const user = userEvent.setup()
    renderApp('/public/timetable')

    const table = await screen.findByRole('table', { name: 'Classes' })
    expect(within(table).getAllByRole('row')).toHaveLength(3)
    expect(within(table).getByText('Cancelled')).toBeInTheDocument()
    expect(within(table).getByText('Lab · G2')).toBeInTheDocument()
    expect(fetchMock.mock.calls.every(([, init]) => !(init?.headers as Record<string, string> | undefined)?.Authorization)).toBe(true)

    await user.selectOptions(screen.getByLabelText('Batch'), 'IT 2025 Batch')
    expect(within(screen.getByRole('table', { name: 'Classes' })).getAllByRole('row')).toHaveLength(2)
  })

  it('says when there are no classes', async () => {
    mockFetch(async () => jsonResponse({ date: '2026-12-14', updatedAt: '2026-12-14T03:00:00Z', classes: [] }))
    renderApp('/public/timetable')
    expect(await screen.findByText('No classes on this day.')).toBeInTheDocument()
  })
})
