// Calls for the coordinator's timetable pages (backend: Member 3's Sessions, FreeSlots,
// Clashes, UnallocatedOfferings and CoordinatorDashboard controllers, plus the academic,
// halls and class-change endpoints they need). Every call needs the user's token.

export type SessionType = 'LECTURE' | 'LAB' | 'TUTORIAL'
/** Where a session came from: the timetable builder, an approved class request, or a CA exam. */
export type SessionSource = 'TIMETABLE' | 'EXTRA' | 'MAKEUP' | 'REVISION' | 'EXAM'
export type Recurrence = 'WEEKLY' | 'ODD_WEEKS' | 'EVEN_WEEKS' | 'ONCE'
export type Weekday = 'MONDAY' | 'TUESDAY' | 'WEDNESDAY' | 'THURSDAY' | 'FRIDAY'
export type SemesterStatus = 'DRAFT' | 'ACTIVE' | 'CLOSED'
export type Severity = 'BLOCKING' | 'WARNING'
export type FixKind = 'OTHER_HALL' | 'OTHER_TIME_SAME_DAY' | 'OTHER_DAY' | 'ONE_CLASS'

export const weekdays: Weekday[] = ['MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY']

export interface Semester {
  id: string
  academicYear: string
  number: number
  startDate: string
  endDate: string
  status: SemesterStatus
}

export interface Offering {
  id: string
  semesterId: string
  subjectCode: string
  subjectName: string
  batchId: string
  batchName: string
  expectedStudents: number
}

export interface Allocation {
  lecturerId: string
  lecturerName: string
  role: 'MAIN' | 'ASSISTANT'
}

export interface Lecturer {
  id: string
  title: string
  fullName: string
  departmentCode: string
}

export interface Hall {
  id: string
  name: string
  buildingName: string
  capacity: number
  hallType: 'LECTURE_HALL' | 'COMPUTER_LAB'
}

/** What POST and PUT /sessions take. Times are Sri Lanka time ("08:15:00"). */
export interface SessionRequest {
  offeringId: string
  lecturerId: string
  hallId: string
  dayOfWeek: Weekday
  startTime: string
  endTime: string
  sessionType: SessionType
  recurrence: Recurrence
  onceDate: string | null
  isOnline: boolean
  groupNumber: number | null
}

export interface Session extends SessionRequest {
  id: string
  semesterId: string
  subjectCode: string
  subjectName: string
  batchId: string
  batchName: string
  lecturerName: string
  hallName: string
  classCount: number
  source: SessionSource
  /** A CA exam has a class in each of its rooms; every other session is in one room. */
  roomCount: number
  /** The CA exam this session holds, or null. Exams are changed on the CA Exams page. */
  examId: string | null
}

/** A clash or warning; date is the class date in Sri Lanka. */
export interface ClashItem {
  code: string
  message: string
  date: string
}

export interface ClashCheck {
  hasHardClashes: boolean
  classCount: number
  hardClashes: ClashItem[]
  warnings: ClashItem[]
}

export interface SessionSaved {
  session: Session
  warnings: ClashItem[]
}

export interface FreeSlot {
  dayOfWeek: Weekday
  startTime: string
  endTime: string
  firstDate: string
  dateCount: number
  score: number
  reasons: string[]
  hallId: string
  hallName: string
  spareSeats: number
  hallCapacity: number
  /** The hall's working equipment, A to Z. */
  hallEquipment: string[]
}

export interface TimetableProblem {
  id: string
  code: string
  severity: Severity
  message: string
  sessionId: string
  subjectCode: string
  batchName: string
  groupNumber: number | null
  lecturerName: string
  hallName: string
  dayOfWeek: Weekday
  startTime: string
  endTime: string
  dates: string[]
  affectsEveryDate: boolean
}

export interface ClashFix {
  rank: number
  kind: FixKind
  description: string
  hallId: string
  hallName: string
  dayOfWeek: Weekday
  startTime: string
  endTime: string
  date: string | null
  occurrenceId: string | null
  applyNow: boolean
  reasons: string[]
  sessionUpdate: SessionRequest | null
}

export interface ClashFixes {
  problem: TimetableProblem
  fixes: ClashFix[]
  note: string | null
}

export interface UnscheduledOffering {
  offeringId: string
  semesterId: string
  subjectCode: string
  subjectName: string
  batchId: string
  batchName: string
  requiredHours: number
  plannedHours: number
  missingHours: number
  status: 'NOT_SCHEDULED' | 'PARTLY_SCHEDULED'
}

export interface CoordinatorDashboard {
  semesterId: string
  academicYear: string
  number: number
  status: SemesterStatus
  sessions: number
  weekStart: string
  classesThisWeek: number
  classesToday: number
  cancelledThisWeek: number
  movedThisWeek: number
  offeringsNotScheduled: number
  offeringsPartlyScheduled: number
  blockingProblems: number
  warningProblems: number
}

interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  total: number
}

/** An error from the API, with what the backend's ProblemDetails said. */
export class TimetableApiError extends Error {
  readonly status: number
  readonly code: string | null
  /** 400 VALIDATION: messages per request field, e.g. { StartTime: ["..."] }. */
  readonly fieldErrors: Record<string, string[]>
  /** 409 timetable clash: every clash and warning. */
  readonly clashes: ClashItem[]
  readonly warnings: ClashItem[]

  constructor(
    status: number,
    message: string,
    details: {
      code?: string | null
      fieldErrors?: Record<string, string[]>
      clashes?: ClashItem[]
      warnings?: ClashItem[]
    } = {},
  ) {
    super(message)
    this.name = 'TimetableApiError'
    this.status = status
    this.code = details.code ?? null
    this.fieldErrors = details.fieldErrors ?? {}
    this.clashes = details.clashes ?? []
    this.warnings = details.warnings ?? []
  }
}

interface ProblemBody {
  title?: string
  detail?: string
  code?: string
  errors?: Record<string, string[]>
  clashes?: ClashItem[]
  warnings?: ClashItem[]
}

async function call<T>(token: string, url: string, init: RequestInit = {}): Promise<T> {
  let response: Response
  try {
    response = await fetch(url, {
      ...init,
      headers: {
        Authorization: `Bearer ${token}`,
        ...(init.body ? { 'Content-Type': 'application/json' } : {}),
      },
    })
  } catch {
    throw new TimetableApiError(0, 'Could not reach the server. Check your connection and try again.')
  }

  if (response.status === 204) return undefined as T

  if (!response.ok) {
    let body: ProblemBody = {}
    try {
      body = (await response.json()) as ProblemBody
    } catch {
      // Not JSON: fall back to a general message.
    }

    const message =
      response.status === 403
        ? 'You do not have access to this.'
        : (body.detail ??
          (body.errors ? 'Some fields need attention.' : null) ??
          body.title ??
          'Something went wrong. Please try again later.')

    throw new TimetableApiError(response.status, message, {
      code: body.code,
      fieldErrors: body.errors,
      clashes: body.clashes,
      warnings: body.warnings,
    })
  }

  return (await response.json()) as T
}

const send = (method: string, body: unknown): RequestInit => ({
  method,
  body: JSON.stringify(body),
})

/** Every page of a paged list (the API returns at most 100 per page). */
async function all<T>(token: string, path: string, params: Record<string, string>) {
  const items: T[] = []
  for (let page = 1; ; page++) {
    const query = new URLSearchParams({ ...params, page: String(page), pageSize: '100' })
    const result = await call<Paged<T>>(token, `${path}?${query}`)
    items.push(...result.items)
    if (items.length >= result.total || result.items.length === 0) return items
  }
}

// ---------- lookups ----------

/** Every semester, ACTIVE first, then newest first. */
export async function listSemesters(token: string) {
  const semesters = await all<Semester>(token, '/api/v1/semesters', {})
  return [...semesters].sort(
    (a, b) =>
      Number(b.status === 'ACTIVE') - Number(a.status === 'ACTIVE') ||
      b.startDate.localeCompare(a.startDate),
  )
}

export function listOfferings(token: string, semesterId: string, batchId?: string) {
  return all<Offering>(token, '/api/v1/offerings', {
    semesterId,
    ...(batchId ? { batchId } : {}),
  })
}

/** Lecturers allocated to an offering: the only ones a session may use. */
export function listAllocations(token: string, offeringId: string) {
  return all<Allocation>(token, '/api/v1/allocations', { offeringId })
}

export function listHalls(token: string) {
  return all<Hall>(token, '/api/v1/halls', {})
}

export function listLecturers(token: string) {
  return all<Lecturer>(token, '/api/v1/lecturers', {})
}

/** "Dr. Nadeesha Perera": the same name the sessions list shows. */
export const lecturerName = (l: Lecturer) => `${l.title} ${l.fullName}`.trim()

// ---------- sessions ----------

/** One batch's, one lecturer's or one hall's sessions in a semester. */
export type SessionFilter = { batchId: string } | { lecturerId: string } | { hallId: string }

export function listSessions(token: string, semesterId: string, filter: SessionFilter) {
  return all<Session>(token, '/api/v1/sessions', { semesterId, ...filter })
}

export function validateSession(token: string, request: SessionRequest) {
  return call<ClashCheck>(token, '/api/v1/sessions/validate', send('POST', request))
}

export function createSession(token: string, request: SessionRequest) {
  return call<SessionSaved>(token, '/api/v1/sessions', send('POST', request))
}

export function updateSession(token: string, id: string, request: SessionRequest) {
  return call<SessionSaved>(token, `/api/v1/sessions/${id}`, send('PUT', request))
}

export function deleteSession(token: string, id: string) {
  return call<void>(token, `/api/v1/sessions/${id}`, { method: 'DELETE' })
}

export function findFreeSlots(
  token: string,
  params: {
    offeringId: string
    lecturerId: string
    minutes: number
    sessionType: SessionType
    groupNumber: number | null
    isOnline: boolean
    limit?: number
    /** WEEKLY (default) or ONCE with from/to dates ("YYYY-MM-DD"). */
    recurrence?: Recurrence
    from?: string
    to?: string
    /** Time window, "HH:MM". */
    earliestStart?: string
    latestEnd?: string
    /** Equipment the hall must have. */
    equipment?: string[]
  },
) {
  const query = new URLSearchParams({
    offeringId: params.offeringId,
    lecturerId: params.lecturerId,
    minutes: String(params.minutes),
    sessionType: params.sessionType,
    isOnline: String(params.isOnline),
    limit: String(params.limit ?? 5),
    ...(params.groupNumber !== null ? { groupNumber: String(params.groupNumber) } : {}),
    ...(params.recurrence ? { recurrence: params.recurrence } : {}),
    ...(params.from ? { from: params.from } : {}),
    ...(params.to ? { to: params.to } : {}),
    ...(params.earliestStart ? { earliestStart: params.earliestStart } : {}),
    ...(params.latestEnd ? { latestEnd: params.latestEnd } : {}),
  })
  for (const id of params.equipment ?? []) query.append('equipment', id)
  return call<FreeSlot[]>(token, `/api/v1/free-slots?${query}`)
}

export interface Equipment {
  id: string
  name: string
}

export function listEquipment(token: string) {
  return all<Equipment>(token, '/api/v1/equipment', {})
}

/** A lecturer's teaching allocations in a semester: the offerings they may plan for. */
export interface LecturerAllocation {
  offeringId: string
  subjectCode: string
  subjectName: string
  batchName: string
  lecturerId: string
  lecturerName: string
}

export function listLecturerAllocations(token: string, lecturerId: string, semesterId: string) {
  return all<LecturerAllocation>(token, '/api/v1/allocations', { lecturerId, semesterId })
}

// ---------- problems, unscheduled, dashboard ----------

export function listProblems(token: string, semesterId: string) {
  return call<TimetableProblem[]>(
    token,
    `/api/v1/clashes?${new URLSearchParams({ semesterId })}`,
  )
}

export function getFixes(token: string, problemId: string) {
  return call<ClashFixes>(token, `/api/v1/clashes/${encodeURIComponent(problemId)}/fixes`)
}

/** Moves one class (Member 5's change handling). Students see the reason. */
export function rescheduleClass(
  token: string,
  occurrenceId: string,
  change: { date: string; startTime: string; endTime: string; hallId?: string; reason: string },
) {
  return call<unknown>(token, `/api/v1/occurrences/${occurrenceId}/reschedule`, send('POST', change))
}

/** Moves one class to another hall at the same time. A clash is a 409 like a session's. */
export function relocateClass(token: string, occurrenceId: string, change: { hallId: string; reason: string }) {
  return call<unknown>(token, `/api/v1/occurrences/${occurrenceId}/relocate`, send('POST', change))
}

export function listUnscheduled(token: string, semesterId: string) {
  return all<UnscheduledOffering>(token, '/api/v1/offerings/unallocated', { semesterId })
}

export function getCoordinatorDashboard(token: string, semesterId?: string) {
  const query = semesterId ? `?${new URLSearchParams({ semesterId })}` : ''
  return call<CoordinatorDashboard>(token, `/api/v1/dashboard/coordinator${query}`)
}
