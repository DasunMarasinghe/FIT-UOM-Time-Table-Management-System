import { createContext } from 'react'
import type { User } from '../services/authService'
import type { Role } from './roles'

/** "local": our sign-in form. "keycloak": Keycloak's sign-in page. "loading": still finding out. */
export type AuthMode = 'local' | 'keycloak' | 'loading'

export interface AuthContextValue {
  /** With several staff roles, user.roles holds only the one chosen in "View as". */
  user: User | null
  /** Every role of the account, whatever the view. Decides which pages may be opened. */
  accountRoles: string[]
  /** The roles this person can switch between; empty when there is nothing to choose. */
  views: Role[]
  /** Changes the menu, dashboard and pages, not what the API allows. */
  viewAs: (role: Role) => void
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
