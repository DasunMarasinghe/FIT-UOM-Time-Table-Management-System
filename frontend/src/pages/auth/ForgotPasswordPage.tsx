import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, Navigate } from 'react-router'
import { requestPasswordReset } from '../../services/meService'
import Field from '../../components/common/Field'
import { useAuth } from '../../auth/useAuth'
import './AuthPages.css'

const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

/** "Forgot Password?": asks for a reset link by email. */
function LocalForgotPasswordPage() {
  const [email, setEmail] = useState('')
  const [fieldError, setFieldError] = useState('')
  const [error, setError] = useState('')
  const [sending, setSending] = useState(false)
  const [sent, setSent] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    const trimmed = email.trim()
    setError('')
    if (!trimmed) return setFieldError('Please enter your email address.')
    if (!emailPattern.test(trimmed)) return setFieldError('Please enter a valid email address.')
    setFieldError('')

    setSending(true)
    try {
      await requestPasswordReset(trimmed)
      setSent(true)
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setSending(false)
    }
  }

  return (
    <main className="auth-simple">
      <section className="auth-simple-card" aria-labelledby="forgot-title">
        <h1 id="forgot-title">Reset your password</h1>
        <p>Enter your university email. We will send you a link to choose a new password.</p>

        {sent ? (
          <p role="status" className="auth-simple-done">
            If an account uses {email.trim()}, a reset link is on its way. Check your inbox; the
            link works once and expires after a day.
          </p>
        ) : (
          <form className="auth-simple-form" onSubmit={submit} noValidate>
            <Field required
              label="Email"
              error={fieldError || undefined}
              className="auth-simple-field"
              errorClassName="auth-simple-error"
            >
              {(input) => (
                <input
                  {...input}
                  type="email"
                  autoComplete="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                />
              )}
            </Field>

            {error && (
              <p role="alert" className="auth-simple-alert">
                {error}
              </p>
            )}

            <button type="submit" className="auth-simple-submit" disabled={sending}>
              {sending ? 'Sending…' : 'Send reset link'}
            </button>
          </form>
        )}

        <Link to="/login" className="auth-simple-back">
          Back to sign in
        </Link>
      </section>
    </main>
  )
}

/** With Keycloak, passwords are reset on Keycloak's sign-in page ("Forgot Password?"). */
export default function ForgotPasswordPage() {
  const { mode } = useAuth()
  return mode === 'keycloak' ? <Navigate to="/login" replace /> : <LocalForgotPasswordPage />
}
