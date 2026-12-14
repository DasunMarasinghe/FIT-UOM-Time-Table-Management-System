import type { RequestStatus, RequestType } from '../../services/requestsService'

export const typeLabels: Record<RequestType, string> = {
  EXTRA: 'Extra Class',
  MAKEUP: 'Makeup Class',
  REVISION: 'Revision Session',
}

/** The short form used next to a module code: "IN2101 · Extra". */
export const shortTypeLabels: Record<RequestType, string> = {
  EXTRA: 'Extra',
  MAKEUP: 'Makeup',
  REVISION: 'Revision',
}

export const statusLabels: Record<RequestStatus, string> = {
  PENDING: 'Pending',
  APPROVED: 'Approved',
  REJECTED: 'Rejected',
  NEEDS_NEW_TIME: 'Needs new time',
  CANCELLED: 'Cancelled',
}

export const statusBadges: Record<RequestStatus, string> = {
  PENDING: 'coord-badge coord-badge-warning',
  APPROVED: 'coord-badge coord-badge-ok',
  REJECTED: 'coord-badge coord-badge-blocking',
  NEEDS_NEW_TIME: 'coord-badge coord-badge-warning',
  CANCELLED: 'coord-badge',
}

/** A request the requester can still change or withdraw. */
export const isOpen = (status: RequestStatus) => status === 'PENDING' || status === 'NEEDS_NEW_TIME'

/** Which stage a representative's request is at, in plain words. */
export function stageLabel(status: RequestStatus, given: number, required: number) {
  if (status === 'APPROVED') return 'Scheduled'
  if (status === 'REJECTED') return 'Decided'
  if (status === 'CANCELLED') return 'Withdrawn'
  if (status === 'NEEDS_NEW_TIME') return 'Choose a new time'
  return required > 1 ? `Approval ${given + 1} of ${required}` : 'Coordinator review'
}
