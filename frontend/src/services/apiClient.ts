// A small fetch wrapper for the account, lecturer, report and free-slot pages.
// Errors come back as ApiError with the API's "code" and per-field messages, so forms
// can show each message next to its field.

export class ApiError extends Error {
  readonly status: number
  readonly code: string | null
  /** Field name (lower camel case, e.g. "newPassword") -> messages. */
  readonly fieldErrors: Record<string, string[]>

  constructor(
    status: number,
    message: string,
    code: string | null = null,
    fieldErrors: Record<string, string[]> = {},
  ) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.fieldErrors = fieldErrors
  }

  /** The first message for a field, matching "fullName" and "FullName" alike. */
  fieldError(field: string): string | undefined {
    const key = Object.keys(this.fieldErrors).find(
      (k) => k.toLowerCase() === field.toLowerCase(),
    )
    return key ? this.fieldErrors[key][0] : undefined
  }
}

interface ProblemBody {
  title?: string
  detail?: string
  message?: string
  code?: string
  errors?: Record<string, string[]>
}

async function send(url: string, token: string | null, init: RequestInit): Promise<Response> {
  try {
    return await fetch(url, {
      ...init,
      headers: {
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...(init.body ? { 'Content-Type': 'application/json' } : {}),
      },
    })
  } catch {
    throw new ApiError(0, 'Could not reach the server. Check your connection and try again.')
  }
}

async function failure(response: Response): Promise<ApiError> {
  let body: ProblemBody = {}
  try {
    body = (await response.json()) as ProblemBody
  } catch {
    // Not JSON: use a general message.
  }

  const message =
    response.status === 403 && !body.detail
      ? 'You do not have access to this.'
      : response.status === 429
        ? 'Too many attempts. Wait a minute and try again.'
        : (body.detail ??
          body.message ??
          (body.errors ? 'Some fields need attention.' : null) ??
          body.title ??
          'Something went wrong. Please try again later.')

  return new ApiError(response.status, message, body.code ?? null, body.errors ?? {})
}

/** Calls the API and returns its JSON (undefined for 202/204 without a body). */
export async function apiCall<T>(
  url: string,
  token: string | null,
  options: { method?: string; body?: unknown } = {},
): Promise<T> {
  const response = await send(url, token, {
    method: options.method ?? 'GET',
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
  })

  if (!response.ok) throw await failure(response)
  if (response.status === 204) return undefined as T

  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

/**
 * Downloads a file that needs the sign-in token (so a plain link cannot be used),
 * e.g. a CSV report or the .ics copy of the timetable.
 */
export async function downloadFile(url: string, token: string, fileName: string) {
  const response = await send(url, token, { method: 'GET' })
  if (!response.ok) throw await failure(response)

  const blob = await response.blob()
  const href = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = href
  link.download = fileName
  document.body.appendChild(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(href)
}
