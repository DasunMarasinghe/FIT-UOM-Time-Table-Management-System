import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useSearchParams, Navigate } from 'react-router'
import { ApiError } from '../../services/apiClient'
import { resetPassword } from '../../services/meService'
import Field from '../../components/common/Field'
import { useAuth } from '../../auth/useAuth'
import './AuthPages.css'

/** Opened from the reset email: /reset-password?email=...&token=... */
function LocalResetPasswordPage() {
  const [params] = useSearchParams()
  const email = params.get('email') ?? ''
  const token = params.get('token') ?? ''

  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [errors, setErrors] = useState<{ password?: string; confirm?: string; general?: string }>({})
  const [saving, setSaving] = useState(false)
  const [done, setDone] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!password) return setErrors({ password: 'Enter a new password.' })
    if (password !== confirm) return setErrors({ confirm: 'The passwords do not match.' })
    setErrors({})

    setSaving(true)
    try {
      await resetPassword(email, token, password)
      setDone(true)
    } catch (e) {
      if (e instanceof ApiError && e.fieldError('newPassword')) {
        setErrors({ password: e.fieldError('newPassword') })
      } else if (e instanceof ApiError && e.fieldError('token')) {
        setErrors({ general: e.fieldError('token') })
      } else {
        setErrors({ general: (e as Error).message })
      }
    } finally {
      setSaving(false)
    }
  }

  const linkBroken = !email || !token

  return (
    <main className="auth-simple">
      <section className="auth-simple-card" aria-labelledby="reset-title">
        <h1 id="reset-title">Choose a new password</h1>

        {linkBroken ? (
          <p role="alert" className="auth-simple-alert">
            This reset link is incomplete. Open the link from the email again, or ask for a new
            one.
          </p>
        ) : done ? (
          <p role="status" className="auth-simple-done">
            Your password was changed. You can now sign in with the new password.
          </p>
        ) : (
          <>
            <p>For {email}. At least 8 characters, with an upper-case letter, a lower-case letter and a number.</p>
            <form className="auth-simple-form" onSubmit={submit} noValidate>
              <Field required
                label="New password"
                error={errors.password}
                className="auth-simple-field"
                errorClassName="auth-simple-error"
              >
                {(input) => (
                  <input
                    {...input}
                    type="password"
                    autoComplete="new-password"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                  />
                )}
              </Field>
              <Field required
                label="Confirm new password"
                error={errors.confirm}
                className="auth-simple-field"
                errorClassName="auth-simple-error"
              >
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

              {errors.general && (
                <p role="alert" className="auth-simple-alert">
                  {errors.general}
                </p>
              )}

              <button type="submit" className="auth-simple-submit" disabled={saving}>
                {saving ? 'Saving…' : 'Set new password'}
              </button>
            </form>
          </>
        )}

        {(linkBroken || (errors.general && !done)) && (
          <Link to="/forgot-password" className="auth-simple-back" style={{ marginRight: 16 }}>
            Get a new link
          </Link>
        )}
        <Link to="/login" className="auth-simple-back">
          {done ? 'Go to sign in' : 'Back to sign in'}
        </Link>
      </section>
    </main>
  )
}

/** With Keycloak, passwords are reset on Keycloak's sign-in page ("Forgot Password?"). */
export default function ResetPasswordPage() {
  const { mode } = useAuth()
  return mode === 'keycloak' ? <Navigate to="/login" replace /> : <LocalResetPasswordPage />
}
