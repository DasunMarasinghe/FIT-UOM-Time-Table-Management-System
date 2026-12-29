import Pagination from '../../components/common/Pagination'
import { usePagedRows } from '../../components/common/usePagedRows'
import { useEffect, useMemo, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import { Roles, hasRole } from '../../auth/roles'
import PageHeader from '../../components/layout/PageHeader'
import { fetchProfile } from '../../services/meService'
import type { Profile } from '../../services/meService'
import { listClassRequests } from '../../services/requestsService'
import type { ClassRequest, RequestStatus, RequestType } from '../../services/requestsService'
import { useSemesters } from '../reports/useSemesters'
import { hhmm, shortDate } from '../student/studentDates'
import RequestDetailsDialog from './RequestDetailsDialog'
import RequestFormDialog from './RequestFormDialog'
import { shortTypeLabels, stageLabel, statusBadges, statusLabels, typeLabels } from './requestText'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

type Mode = 'review' | 'lecturer' | 'rep'

interface Loaded {
  key: number
  requests: ClassRequest[]
  profile: Profile | null
}

const copy: Record<Mode, { title: string; subtitle: string; add?: string; empty: string }> = {
  review: {
    title: 'Class Requests Management',
    subtitle: 'Review and approve extra, makeup and revision class requests',
    empty: 'No class requests match.',
  },
  lecturer: {
    title: 'Lecturer Requests',
    subtitle: 'Request extra, makeup or revision classes for your subjects',
    add: 'Request Class',
    empty: 'You have not sent any class requests yet.',
  },
  rep: {
    title: 'Representative Requests',
    subtitle: 'Ask for a revision session for your batch',
    add: 'Request Revision',
    empty: 'You have not sent any revision requests yet.',
  },
}

/** Screens 05, 21 and 27: one list of class requests, shown for the coordinator, lecturer or representative. */
export default function ClassRequestsPage() {
  const { token, user } = useAuth()
  const mode: Mode =
    hasRole(user, Roles.Coordinator) || hasRole(user, Roles.Admin)
      ? 'review'
      : hasRole(user, Roles.Lecturer)
        ? 'lecturer'
        : 'rep'
  const { semesters } = useSemesters(token)
  const [reload, setReload] = useState(0)
  const [data, setData] = useState<Loaded | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [search, setSearch] = useState('')
  const [type, setType] = useState<RequestType | ''>('')
  const [status, setStatus] = useState<RequestStatus | ''>('')
  const [details, setDetails] = useState<ClassRequest | null>(null)
  const [adding, setAdding] = useState(false)

  useEffect(() => {
    if (!token) return
    let stopped = false
    Promise.all([listClassRequests(token, undefined, mode !== 'review'), mode === 'review' ? Promise.resolve(null) : fetchProfile(token)])
      .then(([requests, profile]) => {
        if (!stopped) setData({ key: reload, requests, profile })
      })
      .catch((e: Error) => {
        if (!stopped) setError(e.message)
      })
    return () => {
      stopped = true
    }
  }, [token, mode, reload])

  const ready = data?.key === reload ? data : null
  const all = useMemo(() => ready?.requests ?? [], [ready])
  const counts = useMemo(
    () => ({
      total: all.length,
      pending: all.filter((r) => r.status === 'PENDING' || r.status === 'NEEDS_NEW_TIME').length,
      approved: all.filter((r) => r.status === 'APPROVED').length,
      rejected: all.filter((r) => r.status === 'REJECTED').length,
    }),
    [all],
  )
  const text = search.trim().toLowerCase()
  const shown = all.filter(
    (r) =>
      (!type || r.type === type) &&
      (!status || r.status === status) &&
      (!text ||
        `${r.subjectCode} ${r.subjectName} ${r.lecturerName} ${r.batchName}`.toLowerCase().includes(text)),
  )
  const attention = all.filter((r) => r.status === 'PENDING').slice(0, 3)

  // A new request goes into the semester that is open now: the first one listed (ACTIVE first).
  const semester = semesters?.find((s) => s.status !== 'CLOSED')
  const profile = ready?.profile ?? null
  const who =
    mode === 'lecturer' && profile?.lecturerId
      ? ({ kind: 'lecturer', lecturerId: profile.lecturerId } as const)
      : mode === 'rep' && profile?.batchName
        ? ({ kind: 'rep', batchName: profile.batchName } as const)
        : null

  const finish = (done: string) => {
    setDetails(null)
    setAdding(false)
    setMessage(done)
    setReload((n) => n + 1)
  }

  const page = copy[mode]
  /** Nobody decides their own request, e.g. a coordinator who also teaches. */
  const canDecide = (r: ClassRequest) => mode === 'review' && r.requestedById !== user?.id

  const shownPage = usePagedRows(shown, (row) => row.id)

  return (
    <>
      <PageHeader title={page.title} subtitle={page.subtitle} />

      <div className="page-body coord-page">
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}
        {!ready && !error && <p role="status">Loading requests…</p>}
        {message && (
          <p role="status" className="coord-success">
            {message}
          </p>
        )}

        {ready && (
          <section aria-label="Summary" className="coord-stats">
            <div className="coord-card">
              <p className="coord-stat-value">{counts.total}</p>
              <p className="coord-stat-label">{mode === 'review' ? 'Total requests' : 'My requests'}</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{counts.pending}</p>
              <p className="coord-stat-label">Pending</p>
            </div>
            <div className="coord-card">
              <p className="coord-stat-value">{counts.approved}</p>
              <p className="coord-stat-label">Approved</p>
            </div>
            {mode === 'review' && (
              <div className="coord-card">
                <p className="coord-stat-value">{counts.rejected}</p>
                <p className="coord-stat-label">Rejected</p>
              </div>
            )}
          </section>
        )}

        <section className="coord-card" aria-labelledby="requests-title">
          <div className="coord-card-head">
            <h2 id="requests-title" className="coord-card-title">
              {mode === 'review' ? 'All requests' : 'My requests'}
            </h2>
            {page.add && (
              <button
                type="button"
                className="coord-button-primary"
                disabled={!who || !semester}
                onClick={() => {
                  setMessage(null)
                  setAdding(true)
                }}
              >
                + {page.add}
              </button>
            )}
          </div>
          {page.add && ready && !who && (
            <p className="coord-muted">
              {mode === 'lecturer'
                ? 'Your account is not linked to a lecturer record yet, so you cannot send requests.'
                : 'Your account has no batch yet, so you cannot send requests.'}
            </p>
          )}

          <div className="filter-row coord-filters">
            <label className="coord-field">
              <span>Search</span>
              <input
                type="search"
                placeholder="Module, batch or lecturer"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </label>
            <label className="coord-field">
              <span>Request type</span>
              <select value={type} onChange={(e) => setType(e.target.value as RequestType | '')}>
                <option value="">All types</option>
                {(Object.keys(typeLabels) as RequestType[]).map((t) => (
                  <option key={t} value={t}>
                    {typeLabels[t]}
                  </option>
                ))}
              </select>
            </label>
            <label className="coord-field">
              <span>Status</span>
              <select value={status} onChange={(e) => setStatus(e.target.value as RequestStatus | '')}>
                <option value="">All statuses</option>
                {(Object.keys(statusLabels) as RequestStatus[]).map((s) => (
                  <option key={s} value={s}>
                    {statusLabels[s]}
                  </option>
                ))}
              </select>
            </label>
          </div>

          {ready && shown.length === 0 && <p className="coord-muted">{page.empty}</p>}

          {ready && shown.length > 0 && (
            <div className="coord-table-wrapper">
              <table className="coord-table coord-table-figma" aria-label="Class requests">
                <thead>
                  <tr>
                    <th scope="col">{mode === 'review' ? 'Module' : 'Module · Type'}</th>
                    {mode === 'review' && <th scope="col">Request type</th>}
                    <th scope="col">{mode === 'review' ? 'Requested by' : 'Batch'}</th>
                    <th scope="col">Class date</th>
                    <th scope="col">{mode === 'rep' ? 'Stage' : 'Status'}</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {shownPage.rows.map((r) => (
                    <tr key={r.id}>
                      <td>
                        {mode === 'review' ? r.subjectCode : `${r.subjectCode} · ${shortTypeLabels[r.type]}`}
                      </td>
                      {mode === 'review' && <td>{typeLabels[r.type]}</td>}
                      <td>{mode === 'review' ? r.lecturerName : r.batchName}</td>
                      <td>
                        {shortDate(r.date)}, {hhmm(r.startTime)}
                      </td>
                      <td>
                        {mode === 'rep' ? (
                          stageLabel(r.status, r.approvalsGiven, r.requiredApprovals)
                        ) : (
                          <span className={statusBadges[r.status]}>{statusLabels[r.status]}</span>
                        )}
                      </td>
                      <td>
                        <button
                          type="button"
                          className="coord-link-button"
                          aria-label={`${canDecide(r) && r.status === 'PENDING' ? 'Review' : 'View'} ${r.subjectCode} ${typeLabels[r.type]}`}
                          onClick={() => {
                            setMessage(null)
                            setDetails(r)
                          }}
                        >
                          {canDecide(r) && r.status === 'PENDING' ? 'Review' : 'View'}
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <Pagination label="Class request pages" {...shownPage.pagination} />
            </div>
          )}
        </section>

        {mode === 'review' && attention.length > 0 && (
          <section className="coord-card" aria-labelledby="attention-title">
            <h2 id="attention-title" className="coord-card-title">
              Requests Needing Attention
            </h2>
            <ul>
              {attention.map((r) => (
                <li key={r.id}>
                  {r.subjectCode} {shortTypeLabels[r.type].toLowerCase()} request from {r.lecturerName} for{' '}
                  {shortDate(r.date)} is waiting for a decision.
                </li>
              ))}
            </ul>
          </section>
        )}
      </div>

      {details && token && (
        <RequestDetailsDialog
          token={token}
          request={details}
          canDecide={canDecide(details)}
          isRequester={details.requestedById === user?.id}
          onChanged={finish}
          onClose={() => setDetails(null)}
        />
      )}
      {adding && token && who && semester && (
        <RequestFormDialog token={token} who={who} semester={semester} onDone={finish} onClose={() => setAdding(false)} />
      )}
    </>
  )
}
