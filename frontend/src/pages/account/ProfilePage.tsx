import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import { ApiError } from '../../services/apiClient'
import Field from '../../components/common/Field'
import {
  changePassword,
  fetchNotificationPreferences,
  fetchProfile,
  saveNotificationPreferences,
  updateProfile,
} from '../../services/meService'
import type { NotificationPreferences, Profile } from '../../services/meService'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'

const roleNames: Record<string, string> = {
  Admin: 'Administrator',
  Coordinator: 'Timetable Coordinator',
  Lecturer: 'Lecturer',
  HallManager: 'Hall Manager',
  StudentRep: 'Student Representative',
  Student: 'Student',
}

/** Screen 29: my details, notification preferences, calendar feed and password. */
export default function ProfilePage() {
  const { token, mode, changePasswordWithKeycloak } = useAuth()
  const [profile, setProfile] = useState<Profile | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    fetchProfile(token)
      .then((p) => {
        if (!cancelled) setProfile(p)
      })
      .catch((e: Error) => {
        if (!cancelled) setError(e.message)
      })
    return () => {
      cancelled = true
    }
  }, [token])

  return (
    <>
      <PageHeader
        title="My Profile"
        subtitle="Manage your contact details and notification preferences"
      />

      <div className="page-body coord-page">
        {!profile && !error && <p role="status">Loading your profile…</p>}
        {error && (
          <p role="alert" className="coord-error">
            {error}
          </p>
        )}

        {profile && token && (
          <>
            <div className="page-grid-2">
              <ProfileDetails token={token} profile={profile} onSaved={setProfile} />
              <Preferences token={token} />
            </div>
            {mode === 'keycloak' ? (
              <KeycloakPassword onChange={changePasswordWithKeycloak} />
            ) : (
              <PasswordForm token={token} />
            )}
          </>
        )}
      </div>
    </>
  )
}

// ---------- Profile details ----------

function ProfileDetails({
  token,
  profile,
  onSaved,
}: {
  token: string
  profile: Profile
  onSaved: (p: Profile) => void
}) {
  const [editing, setEditing] = useState(false)
  const [fullName, setFullName] = useState(profile.fullName)
  const [phone, setPhone] = useState(profile.phoneNumber ?? '')
  const [saving, setSaving] = useState(false)
  const [problem, setProblem] = useState<ApiError | Error | null>(null)
  const [saved, setSaved] = useState(false)

  function startEditing() {
    setFullName(profile.fullName)
    setPhone(profile.phoneNumber ?? '')
    setProblem(null)
    setSaved(false)
    setEditing(true)
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    setProblem(null)
    try {
      onSaved(await updateProfile(token, fullName.trim(), phone))
      setEditing(false)
      setSaved(true)
    } catch (e) {
      setProblem(e as Error)
    } finally {
      setSaving(false)
    }
  }

  const fieldError = (field: string) =>
    problem instanceof ApiError ? problem.fieldError(field) : undefined
  const general = problem && !fieldError('fullName') && !fieldError('phoneNumber') ? problem.message : null

  const roles = profile.roles.map((r) => roleNames[r] ?? r).join(', ')
  const name = profile.lecturerTitle ? `${profile.lecturerTitle} ${profile.fullName}` : profile.fullName

  return (
    <section className="coord-card" aria-labelledby="details-title">
      <h2 id="details-title" className="coord-card-title page-section-head">
        Profile details
      </h2>

      {saved && (
        <p role="status" className="coord-success" style={{ marginBottom: 12 }}>
          Your profile was saved.
        </p>
      )}

      {!editing ? (
        <>
        <dl className="field-boxes">
          <div>
            <dt>Name</dt>
            <dd>{name}</dd>
          </div>
          <div>
            <dt>Email</dt>
            <dd>{profile.email}</dd>
          </div>
          <div>
            <dt>Phone</dt>
            <dd>{profile.phoneNumber ?? 'Not set'}</dd>
          </div>
          <div>
            <dt>Role</dt>
            <dd>{roles}</dd>
          </div>
          {profile.department && (
            <div>
              <dt>Department</dt>
              <dd>{profile.department}</dd>
            </div>
          )}
          {profile.batchName && (
            <div>
              <dt>Batch</dt>
              <dd>{profile.batchName}</dd>
            </div>
          )}
        </dl>
        <button type="button" className="coord-button-primary profile-edit" onClick={startEditing}>
          Edit profile
        </button>
        </>
      ) : (
        <form className="coord-form" onSubmit={save} noValidate>
          <div className="page-grid-2">
            <Field required label="Name" error={fieldError('fullName')}>
              {(input) => (
                <input
                  {...input}
                  value={fullName}
                  onChange={(e) => setFullName(e.target.value)}
                  maxLength={150}
                  required
                />
              )}
            </Field>
            <Field label="Phone (optional)" error={fieldError('phoneNumber')}>
              {(input) => (
                <input
                  {...input}
                  type="tel"
                  value={phone}
                  onChange={(e) => setPhone(e.target.value)}
                  placeholder="+94 71 234 5678"
                  maxLength={20}
                />
              )}
            </Field>
          </div>
          <p className="coord-muted">
            Your email and role are managed by the administrator.
          </p>
          {general && (
            <p role="alert" className="coord-error">
              {general}
            </p>
          )}
          <div className="coord-actions">
            <button type="submit" className="coord-button-primary" disabled={saving}>
              {saving ? 'Saving…' : 'Save'}
            </button>
            <button type="button" className="coord-button" onClick={() => setEditing(false)} disabled={saving}>
              Cancel
            </button>
          </div>
        </form>
      )}
    </section>
  )
}

// ---------- Notification preferences ----------

const preferenceRows: { key: keyof NotificationPreferences; label: string }[] = [
  { key: 'timetableChanges', label: 'Timetable changes' },
  { key: 'requestDecisions', label: 'Request decisions' },
  { key: 'classReminders', label: 'Class reminders' },
  { key: 'emailEnabled', label: 'Email copies' },
]

/** What a row means right now, e.g. "Email + in-app". */
function preferenceText(key: keyof NotificationPreferences, prefs: NotificationPreferences) {
  if (key === 'emailEnabled') return prefs.emailEnabled ? 'Enabled' : 'Off'
  if (!prefs[key]) return 'Off'
  return prefs.emailEnabled ? 'Email + in-app' : 'In-app only'
}

function Preferences({ token }: { token: string }) {
  const [prefs, setPrefs] = useState<NotificationPreferences | null>(null)
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let cancelled = false
    fetchNotificationPreferences(token)
      .then((p) => {
        if (!cancelled) setPrefs(p)
      })
      .catch((e: Error) => {
        if (!cancelled) setMessage({ kind: 'error', text: e.message })
      })
    return () => {
      cancelled = true
    }
  }, [token])

  async function save() {
    if (!prefs) return
    setSaving(true)
    setMessage(null)
    try {
      setPrefs(await saveNotificationPreferences(token, prefs))
      setMessage({ kind: 'ok', text: 'Preferences saved.' })
    } catch (e) {
      setMessage({ kind: 'error', text: (e as Error).message })
    } finally {
      setSaving(false)
    }
  }

  return (
    <section className="coord-card" aria-labelledby="prefs-title">
      <h2 id="prefs-title" className="coord-card-title page-section-head">
        Notification preferences
      </h2>

      {!prefs && !message && <p role="status">Loading preferences…</p>}

      {prefs && (
        <>
          <table className="coord-table prefs-table" aria-label="Notification preferences">
            <thead>
              <tr>
                <th scope="col">Notification</th>
                <th scope="col">Preference</th>
              </tr>
            </thead>
            <tbody>
              {preferenceRows.map((row) => (
                <tr key={row.key}>
                  <td>
                    <label htmlFor={`pref-${row.key}`}>{row.label}</label>
                  </td>
                  <td>
                    <span className="pref-cell">
                      <input
                        id={`pref-${row.key}`}
                        type="checkbox"
                        checked={prefs[row.key]}
                        onChange={(e) => setPrefs({ ...prefs, [row.key]: e.target.checked })}
                      />
                      <span className="pref-value">{preferenceText(row.key, prefs)}</span>
                    </span>
                  </td>
                </tr>
              ))}
              <tr>
                <td>Calendar subscription</td>
                <td>
                  <Link to="/account/calendar" className="coord-link">
                    Personal iCal feed
                  </Link>
                </td>
              </tr>
            </tbody>
          </table>
          <div className="profile-buttons">
            <button type="button" className="coord-button" onClick={save} disabled={saving}>
              {saving ? 'Saving…' : 'Save preferences'}
            </button>
            <Link to="/account/calendar" className="coord-button">
              Calendar feed
            </Link>
          </div>
        </>
      )}

      {message && (
        <p
          role={message.kind === 'error' ? 'alert' : 'status'}
          className={message.kind === 'error' ? 'coord-error' : 'coord-success'}
          style={{ marginTop: 12 }}
        >
          {message.text}
        </p>
      )}
    </section>
  )
}

// ---------- Change password ----------

/** With Keycloak, the password is changed on Keycloak's page; this only sends people there. */
function KeycloakPassword({ onChange }: { onChange: () => void }) {
  return (
    <section className="coord-card" aria-labelledby="security-title">
      <h2 id="security-title" className="coord-card-title page-section-head">
        Account security
      </h2>
      <p className="coord-muted" style={{ marginBottom: 12 }}>
        Your password is kept by the university sign-in (Keycloak). Role permissions are managed by
        the administrator. If you forget your password, use &quot;Forgot Password?&quot; on the
        sign-in page.
      </p>
      <button type="button" className="coord-button-primary" onClick={onChange}>
        Change password
      </button>
    </section>
  )
}

function PasswordForm({ token }: { token: string }) {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [saving, setSaving] = useState(false)
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [done, setDone] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setDone(false)

    const found: Record<string, string> = {}
    if (!current) found.current = 'Enter your current password.'
    if (!next) found.next = 'Enter a new password.'
    else if (next !== confirm) found.confirm = 'The new passwords do not match.'
    setErrors(found)
    if (Object.keys(found).length > 0) return

    setSaving(true)
    try {
      await changePassword(token, current, next)
      setCurrent('')
      setNext('')
      setConfirm('')
      setDone(true)
    } catch (e) {
      const error = e as Error
      if (error instanceof ApiError && (error.fieldError('currentPassword') || error.fieldError('newPassword'))) {
        setErrors({
          ...(error.fieldError('currentPassword') ? { current: error.fieldError('currentPassword')! } : {}),
          ...(error.fieldError('newPassword') ? { next: error.fieldError('newPassword')! } : {}),
        })
      } else {
        setErrors({ general: error.message })
      }
    } finally {
      setSaving(false)
    }
  }

  return (
    <section className="coord-card" aria-labelledby="security-title">
      <h2 id="security-title" className="coord-card-title page-section-head">
        Account security
      </h2>
      <p className="coord-muted" style={{ marginBottom: 12 }}>
        Role permissions are managed by the administrator. If you forget your password, use
        &quot;Forgot Password?&quot; on the sign-in page to get a reset link by email.
      </p>

      <form className="coord-form" onSubmit={submit} noValidate aria-label="Change password">
        <div className="coord-form-grid">
          <Field required label="Current password" error={errors.current}>
            {(input) => (
              <input
                {...input}
                type="password"
                autoComplete="current-password"
                value={current}
                onChange={(e) => setCurrent(e.target.value)}
              />
            )}
          </Field>
          <Field required label="New password" error={errors.next}>
            {(input) => (
              <input
                {...input}
                type="password"
                autoComplete="new-password"
                value={next}
                onChange={(e) => setNext(e.target.value)}
              />
            )}
          </Field>
          <Field required label="Confirm new password" error={errors.confirm}>
            {(input) => (
              <input
                {...input}
                type="password"
                autoComplete="new-password"
                value={confirm}
                onChange={(e) => setConfirm(e.target.value)}
              />
            )}
          </Field>
        </div>
        <p className="coord-muted">
          At least 8 characters, with an upper-case letter, a lower-case letter and a number.
        </p>
        {errors.general && (
          <p role="alert" className="coord-error">
            {errors.general}
          </p>
        )}
        {done && (
          <p role="status" className="coord-success">
            Your password was changed.
          </p>
        )}
        <div className="coord-actions">
          <button type="submit" className="coord-button-primary" disabled={saving}>
            {saving ? 'Changing…' : 'Change password'}
          </button>
        </div>
      </form>
    </section>
  )
}
