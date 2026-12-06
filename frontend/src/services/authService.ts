export interface User {
  id: string
  email: string
  fullName: string
  roles: string[]
}

export interface AuthSession {
  token: string
  expiresAt: string
  user: User
}

export type AuthErrorKind =
  | 'invalid-credentials'
  | 'too-many-attempts'
  | 'network'
  | 'server'

export class AuthError extends Error {
  readonly kind: AuthErrorKind

  constructor(kind: AuthErrorKind, message: string) {
    super(message)
    this.name = 'AuthError'
    this.kind = kind
  }
}

const API_BASE = '/api/auth'

async function request(input: string, init?: RequestInit) {
  try {
    return await fetch(input, init)
  } catch {
    throw new AuthError(
      'network',
      'Could not reach the server. Check your connection and try again.',
    )
  }
}

export async function signIn(
  email: string,
  password: string,
): Promise<AuthSession> {
  const response = await request(`${API_BASE}/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  })

  if (response.status === 401 || response.status === 400) {
    throw new AuthError(
      'invalid-credentials',
      'The email or password is incorrect.',
    )
  }

  if (response.status === 429) {
    throw new AuthError(
      'too-many-attempts',
      'Too many sign-in attempts. Wait a minute and try again.',
    )
  }

  if (!response.ok) {
    throw new AuthError(
      'server',
      'Something went wrong on the server. Please try again later.',
    )
  }

  return (await response.json()) as AuthSession
}

/** Returns the signed-in user, or null if the token is no longer valid. */
export async function fetchCurrentUser(token: string): Promise<User | null> {
  const response = await request(`${API_BASE}/me`, {
    headers: { Authorization: `Bearer ${token}` },
  })

  if (response.status === 401) return null

  if (!response.ok) {
    throw new AuthError('server', 'Could not load the current user.')
  }

  return (await response.json()) as User
}
