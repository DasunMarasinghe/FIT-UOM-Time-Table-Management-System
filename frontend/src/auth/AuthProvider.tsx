import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import type Keycloak from 'keycloak-js'
import { AuthContext } from './AuthContext'
import type { AuthMode } from './AuthContext'
import { startKeycloak } from './keycloak'
import { viewsFor } from './roles'
import type { Role } from './roles'
import {
  fetchCurrentUser,
  getAuthConfig,
  signIn as apiSignIn,
} from '../services/authService'
import type { AuthSession } from '../services/authService'

const STORAGE_KEY = 'timetable.auth'
/** The sign-in mode seen last time, so a Keycloak page does not flash the local form first. */
const MODE_KEY = 'timetable.authMode'
/** Set while someone is signed in with Keycloak, so a reload asks Keycloak to restore it. */
const KEYCLOAK_SIGNED_IN_KEY = 'timetable.keycloakSignedIn'
/** The role last chosen in "View as". Ignored when the person does not have it. */
const VIEW_KEY = 'timetable.viewAs'
/** Renew the Keycloak token when it has less than this many seconds left. */
const TOKEN_MIN_VALIDITY_SECONDS = 30

function loadSession(): AuthSession | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) return null

    const session = JSON.parse(raw) as AuthSession

    if (new Date(session.expiresAt).getTime() <= Date.now()) {
      localStorage.removeItem(STORAGE_KEY)
      return null
    }

    return session
  } catch {
    localStorage.removeItem(STORAGE_KEY)
    return null
  }
}

function initialMode(): AuthMode {
  return localStorage.getItem(MODE_KEY) === 'keycloak' ? 'loading' : 'local'
}

function expiryOf(keycloak: Keycloak): string {
  const exp = keycloak.tokenParsed?.exp
  return new Date(exp ? exp * 1000 : Date.now()).toISOString()
}

export default function AuthProvider({ children }: { children: ReactNode }) {
  const [mode, setMode] = useState<AuthMode>(initialMode)
  const [session, setSession] = useState<AuthSession | null>(() =>
    initialMode() === 'local' ? loadSession() : null,
  )
  const [noAccount, setNoAccount] = useState(false)
  const [chosenView, setChosenView] = useState(() => localStorage.getItem(VIEW_KEY))
  const keycloakRef = useRef<Keycloak | null>(null)

  // Ask the API how people sign in. With Keycloak, finish or restore the Keycloak sign-in.
  useEffect(() => {
    let cancelled = false

    getAuthConfig().then(async (config) => {
      if (cancelled) return
      localStorage.setItem(MODE_KEY, config.mode)

      if (config.mode !== 'keycloak') {
        setMode('local')
        return
      }

      // A token from the API's own sign-in is not accepted any more.
      localStorage.removeItem(STORAGE_KEY)
      setSession(null)
      setMode('loading')

      const wasSignedIn = localStorage.getItem(KEYCLOAK_SIGNED_IN_KEY) === '1'
      const { keycloak, authenticated } = startKeycloak(config, wasSignedIn)
      keycloakRef.current = keycloak

      const signedIn = await authenticated.catch(() => false)

      if (signedIn && keycloak.token) {
        const user = await fetchCurrentUser(keycloak.token).catch(() => null)
        if (cancelled) return

        if (user) {
          localStorage.setItem(KEYCLOAK_SIGNED_IN_KEY, '1')
          setSession({ token: keycloak.token, expiresAt: expiryOf(keycloak), user })
        } else {
          // Signed in at Keycloak, but the timetable has no account for this person.
          localStorage.removeItem(KEYCLOAK_SIGNED_IN_KEY)
          setNoAccount(true)
        }
      } else {
        localStorage.removeItem(KEYCLOAK_SIGNED_IN_KEY)
      }

      // Keycloak tokens are short-lived: renew them in the background.
      keycloak.onTokenExpired = () => {
        keycloak
          .updateToken(TOKEN_MIN_VALIDITY_SECONDS)
          .then(() => {
            const token = keycloak.token
            if (!token) return
            setSession((current) =>
              current ? { ...current, token, expiresAt: expiryOf(keycloak) } : current,
            )
          })
          .catch(() => {
            localStorage.removeItem(KEYCLOAK_SIGNED_IN_KEY)
            setSession(null)
          })
      }

      if (!cancelled) setMode('keycloak')
    })

    return () => {
      cancelled = true
    }
  }, [])

  const signOut = useCallback(() => {
    localStorage.removeItem(STORAGE_KEY)
    setSession(null)

    const keycloak = keycloakRef.current
    if (mode === 'keycloak' && keycloak?.authenticated) {
      localStorage.removeItem(KEYCLOAK_SIGNED_IN_KEY)
      void keycloak.logout({ redirectUri: `${window.location.origin}/login` })
    }
  }, [mode])

  const signIn = useCallback(async (email: string, password: string) => {
    const newSession = await apiSignIn(email, password)
    localStorage.setItem(STORAGE_KEY, JSON.stringify(newSession))
    setSession(newSession)
  }, [])

  const signInWithKeycloak = useCallback((returnTo = '/dashboard') => {
    void keycloakRef.current?.login({ redirectUri: `${window.location.origin}${returnTo}` })
  }, [])

  const changePasswordWithKeycloak = useCallback(() => {
    void keycloakRef.current?.login({
      action: 'UPDATE_PASSWORD',
      redirectUri: window.location.href,
    })
  }, [])

  const viewAs = useCallback((role: Role) => {
    localStorage.setItem(VIEW_KEY, role)
    setChosenView(role)
  }, [])

  const token = session?.token ?? null
  const expiresAt = session?.expiresAt

  // Local sign-in only: check a stored token with the server (it may have been revoked or
  // the signing key may have changed). Network errors keep the session.
  useEffect(() => {
    if (!token || mode !== 'local') return

    let cancelled = false

    fetchCurrentUser(token)
      .then((user) => {
        if (cancelled) return
        if (user === null) {
          signOut()
        } else {
          setSession((current) => (current ? { ...current, user } : current))
        }
      })
      .catch(() => {})

    return () => {
      cancelled = true
    }
  }, [token, mode, signOut])

  // Local sign-in only: sign out automatically when the token expires.
  // (Keycloak tokens are renewed instead, above.)
  useEffect(() => {
    if (!expiresAt || mode !== 'local') return

    const msUntilExpiry = new Date(expiresAt).getTime() - Date.now()
    const timer = setTimeout(signOut, Math.max(msUntilExpiry, 0))

    return () => clearTimeout(timer)
  }, [expiresAt, mode, signOut])

  const value = useMemo(
    () => {
      const account = session?.user ?? null
      const accountRoles = account?.roles ?? []
      const views = viewsFor(accountRoles)
      const view = views.find((r) => r === chosenView) ?? views[0]

      return {
        user: account && view ? { ...account, roles: [view] } : account,
        accountRoles,
        views,
        viewAs,
        token,
        mode,
        noAccount,
        signIn,
        signInWithKeycloak,
        changePasswordWithKeycloak,
        signOut,
      }
    },
    [session, chosenView, viewAs, token, mode, noAccount, signIn, signInWithKeycloak, changePasswordWithKeycloak, signOut],
  )

  // While Keycloak starts, show nothing: the routes would otherwise send people to /login.
  if (mode === 'loading') {
    return (
      <p className="auth-loading" role="status">
        Signing in…
      </p>
    )
  }

  return <AuthContext value={value}>{children}</AuthContext>
}
