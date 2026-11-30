import { Navigate, Outlet, useLocation } from 'react-router'
import { useAuth } from './useAuth'
import type { Role } from './roles'

interface ProtectedRouteProps {
  /** If set, the user must have this role; otherwise they go to the dashboard. */
  role?: Role
}

export default function ProtectedRoute({ role }: ProtectedRouteProps) {
  const { user } = useAuth()
  const location = useLocation()

  if (!user) {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />
  }

  if (role && !user.roles.includes(role)) {
    return <Navigate to="/dashboard" replace />
  }

  return <Outlet />
}
