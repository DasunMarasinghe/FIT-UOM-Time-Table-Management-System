import { act, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import {
  STORAGE_KEY,
  jsonResponse,
  makeSession,
  mockFetch,
  renderApp,
  storeSession,
  testUser,
} from '../test/helpers'

describe('protected routes', () => {
  it.each(['/dashboard', '/timetable', '/some/unknown/page'])(
    'sends a signed-out visitor from %s to the login page',
    (path) => {
      mockFetch(() => jsonResponse(testUser))

      renderApp(path)

      expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
    },
  )

  it('returns to the page the user first asked for after signing in', async () => {
    mockFetch((url) =>
      url.endsWith('/login') ? jsonResponse(makeSession()) : jsonResponse(testUser),
    )
    const user = userEvent.setup()
    renderApp('/timetable')

    await user.type(screen.getByLabelText('Email Address'), 'admin@uom.example')
    await user.type(screen.getByLabelText('Enter Password'), 'Secret123')
    await user.click(screen.getByRole('button', { name: 'Sign In' }))

    // An admin's /timetable is the coordinator's planner (Figma 03 "Semester Timetable Builder").
    expect(await screen.findByRole('heading', { name: 'Semester Timetable Builder' })).toBeInTheDocument()
  })
})

describe('stored session', () => {
  it('keeps the user signed in after a page reload', async () => {
    storeSession(makeSession())
    const fetchMock = mockFetch(() => jsonResponse(testUser))

    renderApp('/dashboard')

    expect(screen.getByRole('heading', { name: 'Administrator Dashboard' })).toBeInTheDocument()

    // The stored token is checked with the server.
    await vi.waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith('/api/auth/me', expect.anything()),
    )
  })

  it('ignores and removes an expired session', () => {
    storeSession(makeSession(-1000))
    const fetchMock = mockFetch(() => jsonResponse(testUser))

    renderApp('/dashboard')

    expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('ignores and removes corrupted stored data', () => {
    localStorage.setItem(STORAGE_KEY, '{not valid json')
    mockFetch(() => jsonResponse(testUser))

    renderApp('/dashboard')

    expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
  })

  it('signs out when the server rejects the stored token', async () => {
    storeSession(makeSession())
    mockFetch(() => new Response(null, { status: 401 }))

    renderApp('/dashboard')

    expect(await screen.findByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
  })

  it('stays signed in if the server is unreachable while checking the token', async () => {
    storeSession(makeSession())
    const fetchMock = mockFetch(() => {
      throw new TypeError('Failed to fetch')
    })

    renderApp('/dashboard')
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalled())

    expect(screen.getByRole('heading', { name: 'Administrator Dashboard' })).toBeInTheDocument()
    expect(localStorage.getItem(STORAGE_KEY)).not.toBeNull()
  })

  it('signs out automatically when the token expires', async () => {
    vi.useFakeTimers()
    storeSession(makeSession(5 * 60 * 1000))
    mockFetch(() => jsonResponse(testUser))

    renderApp('/dashboard')
    expect(screen.getByRole('heading', { name: 'Administrator Dashboard' })).toBeInTheDocument()

    await act(() => vi.advanceTimersByTimeAsync(5 * 60 * 1000 + 100))

    expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
  })
})

describe('sign out', () => {
  it('clears the session and returns to the login page', async () => {
    storeSession(makeSession())
    mockFetch(() => jsonResponse(testUser))
    const user = userEvent.setup()
    renderApp('/dashboard')

    await user.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument()
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
  })
})
