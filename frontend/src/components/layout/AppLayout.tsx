import { NavLink, Outlet, useNavigate } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { primaryRoleLabel, roleLabel } from '../../auth/roles'
import type { Role } from '../../auth/roles'
import { navItemsFor } from './navigation'
import './AppLayout.css'

function NavIcon({ name }: { name: string }) {
  return (
    <img
      src={`/images/icons/${name}.svg`}
      alt=""
      className="sidebar-nav-icon"
      width="20"
      height="20"
    />
  )
}

export default function AppLayout() {
  const { user, views, viewAs, signOut } = useAuth()
  const navigate = useNavigate()

  function handleViewAs(role: Role) {
    viewAs(role)
    // The open page may not be in the new menu.
    navigate('/dashboard')
  }

  function handleSignOut() {
    signOut()
    navigate('/login', { replace: true })
  }

  return (
    <div className="app-layout">
      <aside className="sidebar">
        <div className="sidebar-brand">
          <img
            src="/images/uom-logo.png"
            alt="University of Moratuwa crest"
            className="sidebar-logo"
            width="42"
            height="44"
          />
          <p className="sidebar-brand-name">UOM FIT</p>
        </div>

        <p className="sidebar-system-name">Timetable Management System</p>
        {views.length > 0 ? (
          <label className="sidebar-view">
            <span>View as</span>
            <select value={user?.roles[0]} onChange={(e) => handleViewAs(e.target.value as Role)}>
              {views.map((role) => (
                <option key={role} value={role}>
                  {roleLabel(role)}
                </option>
              ))}
            </select>
          </label>
        ) : (
          <p className="sidebar-role">{primaryRoleLabel(user)}</p>
        )}

        <nav aria-label="Main navigation" className="sidebar-nav">
          {navItemsFor(user).map((item) => (
            <NavLink key={item.to} to={item.to} className="sidebar-nav-item">
              <NavIcon name={item.icon} />
              <span>{item.label}</span>
            </NavLink>
          ))}
        </nav>

        <div className="sidebar-account">
          <NavLink to="/account" className="sidebar-nav-item">
            <NavIcon name="bell" />
            <span className="sidebar-nav-small">Account &amp; notifications</span>
          </NavLink>

          <button
            type="button"
            className="sidebar-nav-item"
            onClick={handleSignOut}
          >
            <NavIcon name="logout" />
            <span>Sign out</span>
          </button>
        </div>

        <footer className="sidebar-footer">
          <p className="sidebar-footer-university">University of Moratuwa</p>
          <p>Faculty of Information Technology</p>
          <p className="sidebar-footer-team">Team VERTEX · 2026</p>
        </footer>
      </aside>

      <main className="main-content">
        <Outlet />
      </main>
    </div>
  )
}
