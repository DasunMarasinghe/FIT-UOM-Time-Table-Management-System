import { Navigate, Outlet, useLocation } from 'react-router'
import { useAuth } from './useAuth'
import type { Role } from './roles'

interface ProtectedRouteProps {
  /** If set, the user must have this role; otherwise they go to the dashboard. */
  role?: Role
  /** If set, the user must have at least one of these roles. */
  anyOf?: Role[]
}

export default function ProtectedRoute({ role, anyOf }: ProtectedRouteProps) {
  const { user, accountRoles } = useAuth()
  const location = useLocation()

  if (!user) {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />
  }

  if (role && !accountRoles.includes(role)) {
    return <Navigate to="/dashboard" replace />
  }

  if (anyOf && !anyOf.some((r) => accountRoles.includes(r))) {
    return <Navigate to="/dashboard" replace />
  }

  return <Outlet />
}
