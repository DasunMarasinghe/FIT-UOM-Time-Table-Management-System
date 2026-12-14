import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { ChangeReport, UtilisationReport, WorkloadReport } from '../../services/reportsService'
import type { Semester } from '../../services/timetableService'

const coordinator: User = {
  id: 'coordinator-1',
  email: 'coordinator@uom.example',
  fullName: 'Timetable Coordinator',
  roles: ['Coordinator'],
}

const semester: Semester = {
  id: 'sem-1',
  academicYear: '2026/2027',
  number: 1,
  startDate: '2026-10-05',
  endDate: '2027-02-26',
  status: 'ACTIVE',
}

const period = { semesterId: 'sem-1', semesterName: '2026/2027 Semester 1', from: '2026-10-05', to: '2027-02-26' }

const workload: WorkloadReport = {
  period,
  lecturers: [
    {
      lecturerId: 'l1', lecturerName: 'Dr. Nadeesha Perera', departmentCode: 'IT', maxWeeklyHours: 12,
      plannedWeeklyHours: 14, averageWeekHours: 13, busiestWeekHours: 14, busiestWeek: '2026-10-12',
      loadPercent: 117, status: 'OVER', canTakeMore: false,
    },
    {
      lecturerId: 'l2', lecturerName: 'Ms. Dilini Herath', departmentCode: 'IDS', maxWeeklyHours: 14,
      plannedWeeklyHours: 0, averageWeekHours: 0, busiestWeekHours: 0, busiestWeek: null,
      loadPercent: 0, status: 'OK', canTakeMore: true,
    },
  ],
}

const utilisation: UtilisationReport = {
  period,
  openHours: 400,
  bookedHours: 120,
  usedPercent: 30,
  halls: [
    {
      hallId: 'h1', hallName: 'Lecture Hall 01', buildingName: 'FIT Building', openHours: 200, bookedHours: 100,
      usedPercent: 50, weeks: [{ weekStart: '2026-10-12', openHours: 40, bookedHours: 30, usedPercent: 75 }],
      peakDay: 'TUESDAY',
    },
  ],
  peakHours: [
    { day: 'MONDAY', from: '08:00:00', to: '10:00:00', usedPercent: 80 },
    { day: 'TUESDAY', from: '08:00:00', to: '10:00:00', usedPercent: 10 },
    { day: 'MONDAY', from: '10:00:00', to: '12:00:00', usedPercent: null },
  ],
}

const changes: ChangeReport = {
  period,
  totals: { cancellations: 2, reschedules: 1, relocations: 0 },
  bySubject: [],
  byLecturer: [],
  byWeek: [{ weekStart: '2026-10-12', counts: { cancellations: 2, reschedules: 1, relocations: 0 } }],
  changes: [
    {
      date: '2026-10-12', startTime: '08:15:00', endTime: '10:15:00', hallName: 'Lecture Hall 01',
      subjectCode: 'IN2101', batchName: 'IT 2024 Batch', lecturerName: 'Dr. Nadeesha Perera', type: 'CANCEL',
      reason: 'Lecturer unwell', newDate: null, newStartTime: null, newEndTime: null, newHallName: null,
      changedBy: 'Timetable Coordinator', changedAt: '2026-10-11T10:00:00Z',
    },
  ],
}

const paged = <T,>(items: T[]) => ({ items, page: 1, pageSize: 100, total: items.length })

function setup(user: User = coordinator) {
  storeSession({ ...makeSession(), user })
  return mockFetch((input) => {
    const { pathname, searchParams } = new URL(input, 'http://localhost')
    if (searchParams.get('format') === 'csv') return new Response('a,b\n1,2', { headers: { 'Content-Type': 'text/csv' } })
    if (pathname === '/api/v1/semesters') return jsonResponse(paged([semester]))
    if (pathname === '/api/v1/reports/workload') return jsonResponse(workload)
    if (pathname === '/api/v1/reports/utilisation') return jsonResponse(utilisation)
    if (pathname === '/api/v1/reports/changes') return jsonResponse(changes)
    if (pathname === '/api/v1/allocations') return jsonResponse({ items: [], page: 1, pageSize: 1, total: 32 })
    if (pathname === '/api/v1/offerings/unallocated') return jsonResponse(paged([{ offeringId: 'o1' }, { offeringId: 'o2' }]))
    return jsonResponse({ message: `Unexpected ${input}` }, 404)
  })
}

describe('Reports (screen 07)', () => {
  it('shows the summary, workload bars and hall utilisation for the active semester', async () => {
    const fetchMock = setup()
    renderApp('/reports')

    const summary = await screen.findByRole('region', { name: 'Summary' })
    expect(within(summary).getByText('30%')).toBeInTheDocument() // hall occupancy
    expect(within(summary).getByText('3')).toBeInTheDocument() // session changes
    expect(within(summary).getByText('2')).toBeInTheDocument() // unscheduled subjects
    expect(within(summary).getByText('Teaching allocations').previousSibling).toHaveTextContent('32')

    const bars = screen.getByRole('list', { name: /Weekly hours/ })
    const perera = within(bars).getByText(/Nadeesha Perera/).closest('li')!
    expect(within(perera).getByText('Over')).toBeInTheDocument()
    expect(within(perera).getByText(/14 h \/ 12 h/)).toBeInTheDocument()

    const halls = screen.getByRole('table', { name: 'Hall utilisation' })
    expect(within(halls).getByText('Lecture Hall 01')).toBeInTheDocument()
    expect(within(halls).getByText('50%')).toBeInTheDocument()
    expect(within(halls).getByText('Tuesday')).toBeInTheDocument() // peak day

    // The department filter narrows the workload list.
    await userEvent.selectOptions(screen.getByLabelText('Department'), 'IDS')
    expect(within(bars).queryByText(/Nadeesha Perera/)).not.toBeInTheDocument()
    expect(within(bars).getByText(/Dilini Herath/)).toBeInTheDocument()

    expect(
      fetchMock.mock.calls.some(([input]) => String(input).includes('/reports/workload?semesterId=sem-1')),
    ).toBe(true)
  })

  it('exports a report as a spreadsheet', async () => {
    const createObjectURL = vi.fn(() => 'blob:csv')
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }))
    const fetchMock = setup()
    renderApp('/reports')

    await screen.findByRole('region', { name: 'Lecturer workload' })
    await userEvent.selectOptions(screen.getByLabelText('Report'), 'workload')
    await userEvent.click(screen.getByRole('button', { name: 'Export spreadsheet' }))

    await waitFor(() => expect(createObjectURL).toHaveBeenCalled())
    expect(
      fetchMock.mock.calls.some(([input]) => String(input) === '/api/v1/reports/workload?semesterId=sem-1&format=csv'),
    ).toBe(true)
  })

  it('exports a report as a PDF', async () => {
    const createObjectURL = vi.fn(() => 'blob:pdf')
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }))
    const fetchMock = setup()
    renderApp('/reports')

    await screen.findByRole('region', { name: 'Lecturer workload' })
    await userEvent.click(screen.getByRole('button', { name: 'Export PDF' }))

    await waitFor(() => expect(createObjectURL).toHaveBeenCalled())
    expect(
      fetchMock.mock.calls.some(([input]) => String(input) === '/api/v1/reports/workload?semesterId=sem-1&format=pdf'),
    ).toBe(true)
  })

  it('is not open to lecturers', async () => {
    setup({ ...coordinator, roles: ['Lecturer'] })
    renderApp('/reports')

    expect(await screen.findByRole('heading', { name: 'Lecturer Dashboard' })).toBeInTheDocument()
  })
})

describe('Utilisation & Change Reports (screen 39)', () => {
  it('shows the peak-hour grid and the changes', async () => {
    setup()
    renderApp('/reports/utilisation')

    const grid = await screen.findByRole('table', { name: 'Peak-hour occupancy' })
    const firstBand = within(grid).getByRole('row', { name: /08:00–10:00/ })
    expect(within(firstBand).getByText('80%')).toHaveClass('heat-4')
    expect(within(firstBand).getByText('10%')).toHaveClass('heat-1')

    const changesSection = screen.getByRole('region', { name: 'Changes this semester' })
    expect(within(changesSection).getByText('Cancellations').previousSibling).toHaveTextContent('2')
    const latest = within(changesSection).getByRole('table', { name: 'Latest changes' })
    expect(within(latest).getByText('Lecturer unwell')).toBeInTheDocument()
    expect(within(latest).getByText('Cancelled')).toBeInTheDocument()
  })

  it('filters by date range', async () => {
    const fetchMock = setup()
    renderApp('/reports/utilisation')
    await screen.findByRole('table', { name: 'Peak-hour occupancy' })

    await userEvent.type(screen.getByLabelText('From'), '2026-11-01')
    await userEvent.type(screen.getByLabelText('To'), '2026-11-30')
    await userEvent.click(screen.getByRole('button', { name: 'Apply dates' }))

    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(([input]) =>
          String(input).includes('/reports/changes?semesterId=sem-1&from=2026-11-01&to=2026-11-30'),
        ),
      ).toBe(true),
    )
  })
})
