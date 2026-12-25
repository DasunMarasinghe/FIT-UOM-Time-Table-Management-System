import { createContext } from 'react'
import type { User } from '../services/authService'

/** "local": our sign-in form. "keycloak": Keycloak's sign-in page. "loading": still finding out. */
export type AuthMode = 'local' | 'keycloak' | 'loading'

export interface AuthContextValue {
  user: User | null
  token: string | null
  mode: AuthMode
  /** Keycloak mode: signed in at Keycloak, but the timetable has no account with that email. */
  noAccount: boolean
  /** Local mode: sign in with email and password. */
  signIn: (email: string, password: string) => Promise<void>
  /** Keycloak mode: go to Keycloak's sign-in page, then come back to returnTo. */
  signInWithKeycloak: (returnTo?: string) => void
  /** Keycloak mode: go to Keycloak's page to change the password, then come back. */
  changePasswordWithKeycloak: () => void
  signOut: () => void
}

export const AuthContext = createContext<AuthContextValue | null>(null)
