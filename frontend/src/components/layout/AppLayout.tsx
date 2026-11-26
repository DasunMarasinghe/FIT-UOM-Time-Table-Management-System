import { NavLink, Outlet, useNavigate } from 'react-router'
import { useAuth } from '../../auth/useAuth'

export default function AppLayout() {
  const { user, signOut } = useAuth()
  const navigate = useNavigate()

  function handleSignOut() {
    signOut()
    navigate('/login', { replace: true })
  }

  return (
    <div className="app-layout">
      <aside className="sidebar">
        <h2>UOM FIT</h2>
        <p>Timetable Management System</p>

        <nav aria-label="Main navigation">
          <NavLink to="/dashboard">Dashboard</NavLink>
          <NavLink to="/timetable">Timetable</NavLink>
        </nav>

        <div className="sidebar-user">
          <p className="sidebar-user-name">{user?.fullName}</p>
          <p className="sidebar-user-email">{user?.email}</p>

          <button
            type="button"
            className="sidebar-signout"
            onClick={handleSignOut}
          >
            Sign out
          </button>
        </div>
      </aside>

      <main className="main-content">
        <Outlet />
      </main>
    </div>
  )
}
