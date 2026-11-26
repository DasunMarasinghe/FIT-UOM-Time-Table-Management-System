import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { AuthContext } from './AuthContext'
import {
  fetchCurrentUser,
  signIn as apiSignIn,
} from '../services/authService'
import type { AuthSession } from '../services/authService'

const STORAGE_KEY = 'timetable.auth'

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

export default function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<AuthSession | null>(loadSession)

  const signOut = useCallback(() => {
    localStorage.removeItem(STORAGE_KEY)
    setSession(null)
  }, [])

  const signIn = useCallback(async (email: string, password: string) => {
    const newSession = await apiSignIn(email, password)
    localStorage.setItem(STORAGE_KEY, JSON.stringify(newSession))
    setSession(newSession)
  }, [])

  const token = session?.token ?? null
  const expiresAt = session?.expiresAt

  // Check a stored token with the server (it may have been revoked or the
  // signing key may have changed). Network errors keep the session.
  useEffect(() => {
    if (!token) return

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
  }, [token, signOut])

  // Sign out automatically when the token expires.
  useEffect(() => {
    if (!expiresAt) return

    const msUntilExpiry = new Date(expiresAt).getTime() - Date.now()
    const timer = setTimeout(signOut, Math.max(msUntilExpiry, 0))

    return () => clearTimeout(timer)
  }, [expiresAt, signOut])

  const value = useMemo(
    () => ({
      user: session?.user ?? null,
      token,
      signIn,
      signOut,
    }),
    [session, token, signIn, signOut],
  )

  return <AuthContext value={value}>{children}</AuthContext>
}
