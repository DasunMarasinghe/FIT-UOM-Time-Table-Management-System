// The audit log (admin only). Backend: AuditLogController.
import { apiCall } from './apiClient'

export type AuditAction = 'CREATE' | 'UPDATE' | 'DELETE'

export interface AuditChange {
  /** The API's field name, e.g. "BatchId". */
  field: string
  from: string | null
  to: string | null
}

export interface AuditEntry {
  id: string
  occurredAt: string
  actorName: string
  action: AuditAction
  entityType: string
  entityName: string
  changes: AuditChange[]
}

export interface AuditFilters {
  search?: string
  entityType?: string
  action?: string
  from?: string
  to?: string
}

/** Newest first. */
export function listAuditEntries(token: string, filters: AuditFilters = {}, page = 1, pageSize = 25) {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  for (const [name, value] of Object.entries(filters)) {
    if (value?.trim()) query.set(name, value.trim())
  }
  return apiCall<{ items: AuditEntry[]; total: number }>(`/api/v1/audit-log?${query}`, token)
}
