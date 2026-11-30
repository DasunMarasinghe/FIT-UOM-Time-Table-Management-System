import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import {
  STORAGE_KEY,
  jsonResponse,
  makeSession,
  mockFetch,
  renderApp,
  storeSession,
  testUser,
} from '../test/helpers'

async function fillAndSubmit(email: string, password: string) {
  const user = userEvent.setup()

  if (email) await user.type(screen.getByLabelText('Email Address'), email)
  if (password) await user.type(screen.getByLabelText('Enter Password'), password)

  await user.click(screen.getByRole('button', { name: 'Sign In' }))
}

describe('LoginPage', () => {
  it('shows field errors and does not call the API when the form is empty', async () => {
    const fetchMock = mockFetch(() => jsonResponse(makeSession()))
    renderApp('/login')

    await fillAndSubmit('', '')

    expect(screen.getByText('Please enter your email address.')).toBeInTheDocument()
    expect(screen.getByText('Please enter your password.')).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('rejects a badly formatted email without calling the API', async () => {
    const fetchMock = mockFetch(() => jsonResponse(makeSession()))
    renderApp('/login')

    await fillAndSubmit('not-an-email', 'Secret123')

    expect(screen.getByText('Please enter a valid email address.')).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('signs in, stores the session and opens the dashboard', async () => {
    const session = makeSession()
    mockFetch((url) =>
      url.endsWith('/login') ? jsonResponse(session) : jsonResponse(testUser),
    )
    renderApp('/login')

    await fillAndSubmit('admin@uom.example', 'Secret123')

    expect(await screen.findByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()
    expect(screen.getByText(testUser.fullName)).toBeInTheDocument()
    expect(JSON.parse(localStorage.getItem(STORAGE_KEY)!)).toEqual(session)
  })

  it('trims spaces around the email before sending it', async () => {
    const fetchMock = mockFetch((url) =>
      url.endsWith('/login') ? jsonResponse(makeSession()) : jsonResponse(testUser),
    )
    renderApp('/login')

    await fillAndSubmit('  admin@uom.example  ', 'Secret123')
    await screen.findByRole('heading', { name: 'Dashboard' })

    const body = JSON.parse(String(fetchMock.mock.calls[0][1]?.body))
    expect(body.email).toBe('admin@uom.example')
  })

  it('shows the wrong-credentials dialog on a 401', async () => {
    mockFetch(() => jsonResponse({ message: 'nope' }, 401))
    renderApp('/login')

    await fillAndSubmit('admin@uom.example', 'Wrong123')

    const dialog = await screen.findByRole('dialog', { name: 'Unable to sign in' })
    expect(dialog).toHaveAttribute('open')
    expect(dialog).toHaveTextContent('The email or password is incorrect.')
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull()
  })

  it('shows a different message when the server cannot be reached', async () => {
    mockFetch(() => {
      throw new TypeError('Failed to fetch')
    })
    renderApp('/login')

    await fillAndSubmit('admin@uom.example', 'Secret123')

    const dialog = await screen.findByRole('dialog', { name: 'Sign-in is unavailable' })
    expect(dialog).toHaveTextContent('Could not reach the server.')
  })

  it('sends a signed-in user straight to the dashboard', async () => {
    storeSession(makeSession())
    mockFetch(() => jsonResponse(testUser))

    renderApp('/login')

    expect(await screen.findByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()
  })
})
