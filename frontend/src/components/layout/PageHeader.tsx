import { useAuth } from '../../auth/useAuth'
import { primaryRoleLabel } from '../../auth/roles'

interface PageHeaderProps {
  title: string
  subtitle?: string
}

export default function PageHeader({ title, subtitle }: PageHeaderProps) {
  const { user } = useAuth()

  return (
    <header className="page-header">
      <div>
        <h1 className="page-header-title">{title}</h1>
        {subtitle && <p className="page-header-subtitle">{subtitle}</p>}
      </div>

      <p className="page-header-role">{primaryRoleLabel(user)}</p>
    </header>
  )
}
