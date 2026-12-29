import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { AuthError } from '../../services/authService'
import './LoginPage.css'

export default function LoginPage() {
  const navigate = useNavigate()
  const location = useLocation()
  const { user, signIn, mode, noAccount, signInWithKeycloak, signOut } = useAuth()
  const redirectTo =
    (location.state as { from?: string } | null)?.from ?? '/dashboard'
  const errorDialog = useRef<HTMLDialogElement>(null)
  const passwordInput = useRef<HTMLInputElement>(null)

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [loading, setLoading] = useState(false)
  const [signInError, setSignInError] = useState({
    title: '',
    message: '',
  })
  const [errors, setErrors] = useState({
    email: '',
    password: '',
  })

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (loading) return

    const trimmedEmail = email.trim()
    const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

    let emailError = ''

    if (!trimmedEmail) {
      emailError = 'Please enter your email address.'
    } else if (!emailPattern.test(trimmedEmail)) {
      emailError = 'Please enter a valid email address.'
    }

    const passwordError = password
      ? ''
      : 'Please enter your password.'

    setErrors({
      email: emailError,
      password: passwordError,
    })

    if (emailError || passwordError) return

    setLoading(true)

    try {
      await signIn(trimmedEmail, password)
      navigate(redirectTo, { replace: true })
    } catch (error) {
      if (error instanceof AuthError && error.kind === 'invalid-credentials') {
        setSignInError({
          title: 'Unable to sign in',
          message:
            'The email or password is incorrect. Check your details and try again.',
        })
      } else if (
        error instanceof AuthError &&
        error.kind === 'too-many-attempts'
      ) {
        setSignInError({ title: 'Too many attempts', message: error.message })
      } else {
        setSignInError({
          title: 'Sign-in is unavailable',
          message:
            error instanceof AuthError
              ? error.message
              : 'Something went wrong. Please try again.',
        })
      }

      errorDialog.current?.showModal()
    } finally {
      setLoading(false)
    }
  }

  if (user) {
    return <Navigate to={redirectTo} replace />
  }

  return (
    <main className="login-page">
      <section className="login-brand" aria-label="Faculty information">
        <header className="login-brand-header">
          <img
            src="/images/uom-logo.png"
            alt="University of Moratuwa crest"
            className="login-logo"
            width="61"
            height="64"
          />

          <div>
            <p className="login-university">University of Moratuwa</p>
            <p className="login-faculty">
              Faculty of Information Technology
            </p>
          </div>
        </header>

        <div className="login-brand-message">
          <img
            src="/images/calendar-month.svg"
            alt=""
            className="login-calendar"
          />

          <h1>
            University Timetable &amp; Lecturer Allocation Management System
          </h1>

          <p>
            A centralized platform for managing academic timetables,
            lecturer allocations, lecture halls, and schedule updates.
          </p>
        </div>

        <footer>Developed by Team VERTEX | 2026</footer>
      </section>

      <section className="login-form-area" aria-label="Sign in">
        <div className="login-form-wrapper">
          <div className="login-card">
            <h2>Welcome back</h2>

            <p className="login-subtitle">
              Sign in to access your faculty timetable.
            </p>

            {mode === 'keycloak' ? (
              <KeycloakSignIn
                noAccount={noAccount}
                onSignIn={() => signInWithKeycloak(redirectTo)}
                onUseAnotherAccount={signOut}
              />
            ) : (
            <form onSubmit={handleSubmit} noValidate aria-busy={loading}>
              <div className="login-field">
                <label className="required-label" htmlFor="login-email">Email Address</label>

                <input
                  id="login-email" aria-required="true"
                  type="email"
                  autoComplete="username"
                  placeholder="Enter your university email"
                  value={email}
                  disabled={loading}
                  aria-invalid={Boolean(errors.email)}
                  aria-describedby={
                    errors.email ? 'login-email-error' : undefined
                  }
                  onChange={(event) => {
                    setEmail(event.target.value)
                    setErrors((previous) => ({
                      ...previous,
                      email: '',
                    }))
                  }}
                />

                {errors.email && (
                  <p
                    id="login-email-error"
                    className="login-field-error"
                    role="alert"
                  >
                    {errors.email}
                  </p>
                )}
              </div>

              <div className="login-field">
                <label className="required-label" htmlFor="login-password">Enter Password</label>

                <div className="login-password-wrapper">
                  <input
                    ref={passwordInput}
                    id="login-password" aria-required="true"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="current-password"
                    placeholder="Enter Your Password"
                    value={password}
                    disabled={loading}
                    aria-invalid={Boolean(errors.password)}
                    aria-describedby={
                      errors.password ? 'login-password-error' : undefined
                    }
                    onChange={(event) => {
                      setPassword(event.target.value)
                      setErrors((previous) => ({
                        ...previous,
                        password: '',
                      }))
                    }}
                  />

                  <button
                    type="button"
                    className="login-eye-button"
                    aria-label={
                      showPassword ? 'Hide password' : 'Show password'
                    }
                    aria-pressed={showPassword}
                    disabled={loading}
                    onClick={() => {
                      setShowPassword((previous) => !previous)
                    }}
                  >
                    <img src="/images/eye.svg" alt="" />
                  </button>
                </div>

                {errors.password && (
                  <p
                    id="login-password-error"
                    className="login-field-error"
                    role="alert"
                  >
                    {errors.password}
                  </p>
                )}
              </div>

              <div className="login-forgot-row">
                <Link to="/forgot-password" className="login-text-button">
                  Forgot Password?
                </Link>
              </div>

              <button
                type="submit"
                className="login-submit"
                disabled={loading}
              >
                {loading ? 'Signing in…' : 'Sign In'}
              </button>

              <p className="login-authorized">
                Authorized faculty users only
              </p>
            </form>
            )}
          </div>
        </div>
      </section>

      <dialog
        ref={errorDialog}
        className="login-dialog"
        aria-labelledby="login-error-title"
        aria-describedby="login-error-description"
        onClose={() => passwordInput.current?.focus()}
      >
        <h2 id="login-error-title">{signInError.title}</h2>

        <p id="login-error-description">{signInError.message}</p>

        <form method="dialog">
          <button type="submit" autoFocus>
            Try again
          </button>
        </form>
      </dialog>

    </main>
  )
}

/** Keycloak mode: Keycloak's page asks for the email and password, so this only sends people there. */
function KeycloakSignIn({
  noAccount,
  onSignIn,
  onUseAnotherAccount,
}: {
  noAccount: boolean
  onSignIn: () => void
  onUseAnotherAccount: () => void
}) {
  if (noAccount) {
    return (
      <div className="login-keycloak">
        <p className="login-field-error" role="alert">
          You signed in, but this account has no access to the timetable system. Ask the
          administrator to create your account, or sign in with another account.
        </p>

        <button type="button" className="login-submit" onClick={onUseAnotherAccount}>
          Use another account
        </button>
      </div>
    )
  }

  return (
    <div className="login-keycloak">
      <button type="button" className="login-submit" onClick={onSignIn}>
        Sign In
      </button>

      <p className="login-authorized">To reset your password, select Sign In and then Forgot password?</p>
      <p className="login-authorized">Authorized faculty users only</p>
    </div>
  )
}
