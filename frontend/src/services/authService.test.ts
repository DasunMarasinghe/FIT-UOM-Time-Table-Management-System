import { describe, expect, it, vi } from 'vitest'
import { AuthError, fetchCurrentUser, getAuthConfig, signIn } from './authService'
import { jsonResponse, makeSession, mockFetch, testUser } from '../test/helpers'

async function captureError(promise: Promise<unknown>) {
  try {
    await promise
  } catch (error) {
    return error
  }
  throw new Error('Expected the promise to reject.')
}

describe('getAuthConfig', () => {
  it.each([true, false])('uses the tunnel only on its exact origin (match %s)', async (match) => {
    const keycloakUrl = 'http://localhost:8181'
    vi.stubGlobal('fetch', async () => jsonResponse({
      mode: 'keycloak', keycloakUrl, realm: 'fit-timetable', clientId: 'timetable-web',
      devTunnelOrigin: match ? window.location.origin : 'https://other.devtunnels.ms',
    }))
    await expect(getAuthConfig()).resolves.toMatchObject({
      keycloakUrl: match ? window.location.origin : keycloakUrl,
    })
  })
})

describe('signIn', () => {
  it('posts the credentials as JSON and returns the session', async () => {
    const session = makeSession()
    const fetchMock = mockFetch(() => jsonResponse(session))

    await expect(signIn('admin@uom.example', 'Secret123')).resolves.toEqual(
      session,
    )

    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/auth/login')
    expect(init?.method).toBe('POST')
    expect(JSON.parse(String(init?.body))).toEqual({
      email: 'admin@uom.example',
      password: 'Secret123',
    })
  })

  it.each([401, 400])(
    'reports invalid credentials when the API returns %i',
    async (status) => {
      mockFetch(() => jsonResponse({ message: 'nope' }, status))

      const error = await captureError(signIn('a@b.com', 'x'))

      expect(error).toBeInstanceOf(AuthError)
      expect((error as AuthError).kind).toBe('invalid-credentials')
    },
  )

  it('reports a server error for 5xx responses', async () => {
    mockFetch(() => jsonResponse({}, 500))

    const error = await captureError(signIn('a@b.com', 'x'))

    expect((error as AuthError).kind).toBe('server')
  })

  it('reports too many attempts when the server rate-limits sign-in', async () => {
    mockFetch(() => jsonResponse({ code: 'RATE_LIMITED' }, 429))

    const error = await captureError(signIn('a@b.com', 'x'))

    expect((error as AuthError).kind).toBe('too-many-attempts')
    expect((error as AuthError).message).toMatch(/wait a minute/i)
  })

  it('reports a network error when the server cannot be reached', async () => {
    mockFetch(() => {
      throw new TypeError('Failed to fetch')
    })

    const error = await captureError(signIn('a@b.com', 'x'))

    expect((error as AuthError).kind).toBe('network')
  })
})

describe('fetchCurrentUser', () => {
  it('sends the token and returns the user', async () => {
    const fetchMock = mockFetch(() => jsonResponse(testUser))

    await expect(fetchCurrentUser('abc')).resolves.toEqual(testUser)

    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/auth/me')
    expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer abc')
  })

  it('returns null when the token is rejected', async () => {
    mockFetch(() => new Response(null, { status: 401 }))

    await expect(fetchCurrentUser('bad')).resolves.toBeNull()
  })

  it('throws a server error for other failures', async () => {
    mockFetch(() => new Response(null, { status: 503 }))

    const error = await captureError(fetchCurrentUser('abc'))

    expect((error as AuthError).kind).toBe('server')
  })
})
