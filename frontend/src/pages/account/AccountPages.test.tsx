import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, makeSession, mockFetch, renderApp, storeSession } from '../../test/helpers'
import type { User } from '../../services/authService'
import type { NotificationPreferences, Profile } from '../../services/meService'

const lecturer: User = {
  id: 'lecturer-1',
  email: 'lecturer@uom.example',
  fullName: 'Kasun Wijesinghe',
  roles: ['Lecturer'],
}

const profile: Profile = {
  id: 'lecturer-1',
  email: 'lecturer@uom.example',
  fullName: 'Kasun Wijesinghe',
  phoneNumber: null,
  roles: ['Lecturer'],
  department: 'Information Technology',
  batchName: null,
  lecturerId: 'lec-1',
  lecturerTitle: 'Dr.',
}

const prefs: NotificationPreferences = {
  timetableChanges: true,
  requestDecisions: true,
  classReminders: false,
  emailEnabled: true,
}

type Handler = (url: URL, init?: RequestInit) => Response | undefined

/** Signed in as the lecturer; `extra` answers calls before the defaults. */
function setup(extra: Handler = () => undefined) {
  storeSession({ ...makeSession(), user: lecturer })
  return mockFetch((input, init) => {
    const url = new URL(input, 'http://localhost')
    const answer = extra(url, init)
    if (answer) return answer
    if (url.pathname === '/api/v1/me/profile') return jsonResponse(profile)
    if (url.pathname === '/api/v1/me/notification-preferences') return jsonResponse(prefs)
    if (url.pathname === '/api/v1/me/calendar-feed')
      return jsonResponse({ active: false, createdAt: null, lastAccessedAt: null })
    return jsonResponse({ message: `Unexpected ${input}` }, 404)
  })
}

const bodyOf = (init?: RequestInit) => JSON.parse(String(init?.body)) as Record<string, unknown>

describe('My Profile (screen 29)', () => {
  it('shows the profile and saves a new name and phone number', async () => {
    const fetchMock = setup((url, init) =>
      url.pathname === '/api/v1/me/profile' && init?.method === 'PUT'
        ? jsonResponse({ ...profile, ...bodyOf(init) })
        : undefined,
    )
    renderApp('/account')

    const details = await screen.findByRole('region', { name: 'Profile details' })
    expect(within(details).getByText('Dr. Kasun Wijesinghe')).toBeInTheDocument()
    expect(within(details).getByText('Information Technology')).toBeInTheDocument()
    expect(within(details).getByText('Not set')).toBeInTheDocument()

    await userEvent.click(within(details).getByRole('button', { name: 'Edit profile' }))
    await userEvent.type(within(details).getByLabelText('Phone (optional)'), '+94 71 234 5678')
    await userEvent.click(within(details).getByRole('button', { name: 'Save' }))

    expect(await within(details).findByText('Your profile was saved.')).toBeInTheDocument()
    expect(within(details).getByText('+94 71 234 5678')).toBeInTheDocument()

    const put = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')
    expect(bodyOf(put?.[1])).toEqual({ fullName: 'Kasun Wijesinghe', phoneNumber: '+94 71 234 5678' })
  })

  it('shows the server\'s message next to a bad field', async () => {
    setup((url, init) =>
      url.pathname === '/api/v1/me/profile' && init?.method === 'PUT'
        ? jsonResponse(
            { status: 400, code: 'VALIDATION', errors: { PhoneNumber: ['Enter a phone number, e.g. +94 71 234 5678.'] } },
            400,
          )
        : undefined,
    )
    renderApp('/account')

    const details = await screen.findByRole('region', { name: 'Profile details' })
    await userEvent.click(within(details).getByRole('button', { name: 'Edit profile' }))
    await userEvent.type(within(details).getByLabelText('Phone (optional)'), 'call me')
    await userEvent.click(within(details).getByRole('button', { name: 'Save' }))

    expect(await within(details).findByText('Enter a phone number, e.g. +94 71 234 5678.')).toBeInTheDocument()
  })

  it('saves notification preferences', async () => {
    const fetchMock = setup((url, init) =>
      url.pathname === '/api/v1/me/notification-preferences' && init?.method === 'PUT'
        ? jsonResponse(bodyOf(init))
        : undefined,
    )
    renderApp('/account')

    const reminders = await screen.findByLabelText('Class reminders')
    expect(reminders).not.toBeChecked()
    await userEvent.click(reminders)
    await userEvent.click(screen.getByRole('button', { name: 'Save preferences' }))

    expect(await screen.findByText('Preferences saved.')).toBeInTheDocument()
    const put = fetchMock.mock.calls.find(
      ([input, init]) => String(input).includes('notification-preferences') && init?.method === 'PUT',
    )
    expect(bodyOf(put?.[1])).toMatchObject({ classReminders: true })
  })

  it('changes the password, checking the two new ones match first', async () => {
    const fetchMock = setup((url) =>
      url.pathname === '/api/auth/change-password' ? new Response(null, { status: 204 }) : undefined,
    )
    renderApp('/account')

    const form = await screen.findByRole('form', { name: 'Change password' })
    await userEvent.type(within(form).getByLabelText('Current password'), 'OldPassword1')
    await userEvent.type(within(form).getByLabelText('New password'), 'NewPassword1')
    await userEvent.type(within(form).getByLabelText('Confirm new password'), 'Different1')
    await userEvent.click(within(form).getByRole('button', { name: 'Change password' }))

    expect(within(form).getByText('The new passwords do not match.')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([input]) => String(input).includes('change-password'))).toBe(false)

    await userEvent.clear(within(form).getByLabelText('Confirm new password'))
    await userEvent.type(within(form).getByLabelText('Confirm new password'), 'NewPassword1')
    await userEvent.click(within(form).getByRole('button', { name: 'Change password' }))

    expect(await within(form).findByText('Your password was changed.')).toBeInTheDocument()
  })

  it('shows a wrong current password next to that field', async () => {
    setup((url) =>
      url.pathname === '/api/auth/change-password'
        ? jsonResponse({ code: 'VALIDATION', errors: { currentPassword: ['The current password is incorrect.'] } }, 400)
        : undefined,
    )
    renderApp('/account')

    const form = await screen.findByRole('form', { name: 'Change password' })
    await userEvent.type(within(form).getByLabelText('Current password'), 'Wrong1234')
    await userEvent.type(within(form).getByLabelText('New password'), 'NewPassword1')
    await userEvent.type(within(form).getByLabelText('Confirm new password'), 'NewPassword1')
    await userEvent.click(within(form).getByRole('button', { name: 'Change password' }))

    expect(await within(form).findByText('The current password is incorrect.')).toBeInTheDocument()
  })
})

describe('Calendar Export (screen 37)', () => {
  it('makes a feed link and shows it once, with subscribe links', async () => {
    setup((url, init) =>
      url.pathname === '/api/v1/me/calendar-feed' && init?.method === 'POST'
        ? jsonResponse({ path: '/calendar/secret-token.ics' })
        : undefined,
    )
    renderApp('/account/calendar')

    expect(await screen.findByText(/You have no feed link yet/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Generate feed link' }))

    const input = await screen.findByLabelText('Feed link')
    expect(input).toHaveValue(`${window.location.origin}/calendar/secret-token.ics`)
    expect(screen.getByRole('link', { name: 'Add to Google Calendar' }).getAttribute('href')).toContain(
      encodeURIComponent('webcal://'),
    )
    expect(screen.getByRole('button', { name: 'Turn off feed link' })).toBeInTheDocument()
  })

  it('downloads the .ics copy with the sign-in token', async () => {
    const createObjectURL = vi.fn(() => 'blob:ics')
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }))
    const fetchMock = setup((url) =>
      url.pathname === '/api/v1/me/calendar.ics'
        ? new Response('BEGIN:VCALENDAR', { headers: { 'Content-Type': 'text/calendar' } })
        : undefined,
    )
    renderApp('/account/calendar')

    await userEvent.click(await screen.findByRole('button', { name: 'Download .ics' }))

    await waitFor(() => expect(createObjectURL).toHaveBeenCalled())
    const call = fetchMock.mock.calls.find(([input]) => String(input).endsWith('/calendar.ics'))
    expect((call?.[1]?.headers as Record<string, string>).Authorization).toBe('Bearer test-token')
  })
})

describe('Forgot and reset password', () => {
  it('the sign-in page links to the reset page, which sends a link', async () => {
    const fetchMock = mockFetch((input) =>
      String(input).endsWith('/api/auth/forgot-password')
        ? jsonResponse({ message: 'If an account uses that email…' }, 202)
        : jsonResponse({}, 404),
    )
    renderApp('/login')

    await userEvent.click(screen.getByRole('link', { name: 'Forgot Password?' }))
    expect(screen.getByRole('heading', { name: 'Reset your password' })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Send reset link' }))
    expect(screen.getByText('Please enter your email address.')).toBeInTheDocument()

    await userEvent.type(screen.getByLabelText('Email'), 'lecturer@uom.example')
    await userEvent.click(screen.getByRole('button', { name: 'Send reset link' }))

    expect(await screen.findByText(/a reset link is on its way/)).toBeInTheDocument()
    expect(bodyOf(fetchMock.mock.calls[0][1])).toEqual({ email: 'lecturer@uom.example' })
  })

  it('sets a new password from the emailed link', async () => {
    const fetchMock = mockFetch(() => new Response(null, { status: 204 }))
    renderApp('/reset-password?email=lecturer%40uom.example&token=abc%2B123')

    await userEvent.type(screen.getByLabelText('New password'), 'ResetPassword1')
    await userEvent.type(screen.getByLabelText('Confirm new password'), 'ResetPassword1')
    await userEvent.click(screen.getByRole('button', { name: 'Set new password' }))

    expect(await screen.findByText(/Your password was changed/)).toBeInTheDocument()
    expect(bodyOf(fetchMock.mock.calls[0][1])).toEqual({
      email: 'lecturer@uom.example',
      token: 'abc+123',
      newPassword: 'ResetPassword1',
    })
  })

  it('explains an expired link and offers a new one', async () => {
    mockFetch(() =>
      jsonResponse(
        { code: 'VALIDATION', errors: { token: ['This reset link is invalid or has expired. Ask for a new one.'] } },
        400,
      ),
    )
    renderApp('/reset-password?email=lecturer%40uom.example&token=old')

    await userEvent.type(screen.getByLabelText('New password'), 'ResetPassword1')
    await userEvent.type(screen.getByLabelText('Confirm new password'), 'ResetPassword1')
    await userEvent.click(screen.getByRole('button', { name: 'Set new password' }))

    expect(await screen.findByText(/invalid or has expired/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Get a new link' })).toHaveAttribute('href', '/forgot-password')
  })

  it('a link without its token is reported as incomplete', () => {
    renderApp('/reset-password?email=lecturer%40uom.example')

    expect(screen.getByRole('alert')).toHaveTextContent('This reset link is incomplete')
  })
})
