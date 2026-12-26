import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession, testUser } from '../../test/helpers'
import type { AuditEntry } from '../../services/auditService'
import { fieldLabel } from './auditText'

const entries: AuditEntry[] = [
  {
    id: 'a2', occurredAt: '2026-12-26T06:30:00Z', actorName: 'System Administrator', action: 'UPDATE',
    entityType: 'HALL', entityName: 'Lab 01', changes: [{ field: 'Capacity', from: '40', to: '60' }],
  },
  {
    id: 'a1', occurredAt: '2026-12-26T06:00:00Z', actorName: 'Test Coordinator', action: 'DELETE',
    entityType: 'SESSION', entityName: 'IN2101 for IT 2024 Batch, Monday 08:15', changes: [],
  },
]

function setup(total = entries.length) {
  storeSession(makeSession())
  return mockFetch((url) => {
    if (url.startsWith('/api/v1/audit-log')) return jsonResponse({ items: entries, page: 1, pageSize: 25, total })
    return jsonResponse(testUser)
  })
}

describe('Audit Log', () => {
  it('lists who changed what, in Sri Lanka time', async () => {
    setup()
    renderApp('/admin/audit-log')

    const table = await screen.findByRole('table', { name: 'Audit log' })
    const row = within(table).getByText('Lab 01').closest('tr')!
    expect(within(row).getByText('System Administrator')).toBeInTheDocument()
    expect(within(row).getByText('Changed')).toBeInTheDocument()
    expect(within(row).getByText(/40 → 60/)).toBeInTheDocument()
    expect(within(row).getByText(/12:00/)).toBeInTheDocument()
  })

  it('sends the filters and goes back to the first page', async () => {
    const fetchMock = setup(60)
    const user = userEvent.setup()
    renderApp('/admin/audit-log')
    await screen.findByText('Page 1 of 3')
    await user.click(screen.getByRole('button', { name: 'Older' }))
    await screen.findByText('Page 2 of 3')

    await user.selectOptions(screen.getByLabelText('Record'), 'Hall')

    await waitFor(() => {
      const last = String(fetchMock.mock.calls.at(-1)![0])
      expect(last).toContain('entityType=HALL')
      expect(last).toContain('page=1&')
    })
  })

  it('shows the latest changes on the admin dashboard', async () => {
    setup()
    renderApp('/dashboard')

    expect(await screen.findByText('Changed hall: Lab 01')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open the audit log' })).toHaveAttribute('href', '/admin/audit-log')
  })

  it('turns field names into words', () => {
    expect(fieldLabel('MaxWeeklyHours')).toBe('Max weekly hours')
    expect(fieldLabel('BatchId')).toBe('Batch')
  })
})
