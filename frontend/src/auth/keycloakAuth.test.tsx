import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, renderApp, STORAGE_KEY, testUser } from '../test/helpers'

// The real adapter talks to a Keycloak server; these tests replace it.
const keycloak = {
  token: undefined as string | undefined,
  tokenParsed: undefined as { exp: number } | undefined,
  authenticated: false,
  login: vi.fn(),
  logout: vi.fn(),
  updateToken: vi.fn(),
  onTokenExpired: undefined as (() => void) | undefined,
}
let signedInAtKeycloak = false

vi.mock('./keycloak', () => ({
  startKeycloak: () => ({ keycloak, authenticated: Promise.resolve(signedInAtKeycloak) }),
}))

const keycloakConfig = {
  mode: 'keycloak',
  keycloakUrl: 'http://localhost:8180',
  realm: 'fit-timetable',
  clientId: 'timetable-web',
}

/** The API: Keycloak mode, and /me answers with the given status. */
function mockApi(meStatus: number) {
  const calls: string[] = []
  vi.stubGlobal('fetch', async (input: RequestInfo | URL) => {
    const url = String(input)
    calls.push(url)
    if (url === '/api/auth/config') return jsonResponse(keycloakConfig)
    if (url === '/api/auth/me') {
      return meStatus === 200 ? jsonResponse(testUser) : new Response(null, { status: meStatus })
    }
    return jsonResponse({})
  })
  return calls
}

function signInAtKeycloak() {
  signedInAtKeycloak = true
  keycloak.authenticated = true
  keycloak.token = 'keycloak-token'
  keycloak.tokenParsed = { exp: Math.floor(Date.now() / 1000) + 300 }
}

describe('Sign-in with Keycloak', () => {
  beforeEach(() => {
    signedInAtKeycloak = false
    keycloak.authenticated = false
    keycloak.token = undefined
    keycloak.tokenParsed = undefined
    keycloak.login.mockReset()
    keycloak.logout.mockReset()
  })

  afterEach(() => {
    localStorage.clear()
    vi.unstubAllGlobals()
  })

  it('shows only a Sign In button that goes to Keycloak, with no password field', async () => {
    mockApi(401)
    renderApp('/login')

    // The first visit starts with the local form until the API says "keycloak".
    await waitFor(() => expect(screen.queryByLabelText('Enter Password')).not.toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: 'Sign In' }))

    expect(keycloak.login).toHaveBeenCalledWith({
      redirectUri: `${window.location.origin}/dashboard`,
    })
  })

  it('opens the app with the Keycloak token and keeps no token in localStorage', async () => {
    signInAtKeycloak()
    const calls = mockApi(200)
    renderApp('/login')

    expect(await screen.findByRole('heading', { name: /dashboard/i })).toBeInTheDocument()
    expect(calls).toContain('/api/auth/me')
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
  })

  it('explains when the Keycloak account has no timetable account', async () => {
    signInAtKeycloak()
    mockApi(401)
    renderApp('/login')

    expect(await screen.findByRole('alert')).toHaveTextContent(/no access to the timetable system/)
    await userEvent.click(screen.getByRole('button', { name: 'Use another account' }))
    expect(keycloak.logout).toHaveBeenCalled()
  })

  it('sends the forgot-password page to the sign-in page', async () => {
    mockApi(401)
    renderApp('/forgot-password')

    await waitFor(() => expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument())
    expect(await screen.findByRole('button', { name: 'Sign In' })).toBeInTheDocument()
    expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument()
  })
})
