import { createContext } from 'react'
import type { User } from '../services/authService'

export interface AuthContextValue {
  user: User | null
  token: string | null
  signIn: (email: string, password: string) => Promise<void>
  signOut: () => void
}

export const AuthContext = createContext<AuthContextValue | null>(null)
