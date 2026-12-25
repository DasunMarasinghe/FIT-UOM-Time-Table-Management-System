import { render } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { vi } from 'vitest'
import AuthProvider from '../auth/AuthProvider'
import AppRoutes from '../routes/AppRoutes'
import type { AuthSession, User } from '../services/authService'

export const STORAGE_KEY = 'timetable.auth'

export const testUser: User = {
  id: 'user-1',
  email: 'admin@uom.example',
  fullName: 'System Administrator',
  roles: ['Admin'],
}

export function makeSession(expiresInMs = 60 * 60 * 1000): AuthSession {
  return {
    token: 'test-token',
    expiresAt: new Date(Date.now() + expiresInMs).toISOString(),
    user: testUser,
  }
}

export function storeSession(session: AuthSession) {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(session))
}

export function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

type FetchHandler = (
  url: string,
  init?: RequestInit,
) => Response | Promise<Response>

/**
 * Replaces window.fetch for one test. Returns the mock to inspect calls. The sign-in mode
 * request (/api/auth/config) is answered with "local" and is not passed to the handler or
 * recorded, so tests only see the calls their page makes.
 */
export function mockFetch(handler: FetchHandler) {
  const fetchMock = vi.fn(
    async (input: RequestInfo | URL, init?: RequestInit) =>
      handler(String(input), init),
  )

  vi.stubGlobal('fetch', async (input: RequestInfo | URL, init?: RequestInit) =>
    String(input) === '/api/auth/config'
      ? jsonResponse({ mode: 'local' })
      : fetchMock(input, init),
  )

  return fetchMock
}

/** Renders the whole app (real routes + auth) starting at a given path. */
export function renderApp(initialPath = '/login') {
  return render(
    <MemoryRouter initialEntries={[initialPath]}>
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </MemoryRouter>,
  )
}
