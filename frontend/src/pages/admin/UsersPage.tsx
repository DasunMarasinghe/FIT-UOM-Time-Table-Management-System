import { useEffect, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import {
  UsersApiError,
  createUser,
  listBatches,
  listUsers,
} from '../../services/usersService'
import type { Batch, UserListItem } from '../../services/usersService'
import './UsersPage.css'

// Must match Roles in backend/Timetable.Api/Data/DbSeeder.cs.
const roleOptions = [
  { value: 'Student', label: 'Student' },
  { value: 'StudentRep', label: 'Student representative' },
  { value: 'Lecturer', label: 'Lecturer' },
  { value: 'Coordinator', label: 'Coordinator' },
  { value: 'HallManager', label: 'Hall manager' },
  { value: 'Admin', label: 'Administrator' },
]

const roleLabel = (role: string) =>
  roleOptions.find((r) => r.value === role)?.label ?? role

type ListState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; users: UserListItem[]; total: number }

export default function UsersPage() {
  const { token } = useAuth()
  const [roleFilter, setRoleFilter] = useState('')
  const [search, setSearch] = useState('')
  const [list, setList] = useState<ListState>({ status: 'loading' })
  const [reload, setReload] = useState(0)
  const [formOpen, setFormOpen] = useState(false)
  const [success, setSuccess] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    let cancelled = false

    // Wait a moment while the admin is typing in the search box.
    const timer = setTimeout(() => {
      listUsers(token, { role: roleFilter, search })
        .then(({ items, total }) => {
          if (!cancelled) setList({ status: 'ready', users: items, total })
        })
        .catch((error: Error) => {
          if (!cancelled) setList({ status: 'error', message: error.message })
        })
    }, 250)

    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [token, roleFilter, search, reload])

  function handleCreated(user: UserListItem) {
    setFormOpen(false)
    setSuccess(`${user.fullName} can now sign in with ${user.email}.`)
    setReload((n) => n + 1)
  }

  return (
    <>
      <PageHeader title="Users & Access" subtitle="Create accounts and see who can sign in" />

      <div className="page-body users-page">
        <div className="users-toolbar">
          <div className="users-filters">
            <label>
              <span>Role</span>
              <select value={roleFilter} onChange={(e) => setRoleFilter(e.target.value)}>
                <option value="">All roles</option>
                {roleOptions.map((r) => (
                  <option key={r.value} value={r.value}>
                    {r.label}
                  </option>
                ))}
              </select>
            </label>
            <label>
              <span>Search</span>
              <input
                type="search"
                placeholder="Name or email"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </label>
          </div>

          {!formOpen && (
            <button
              type="button"
              className="users-primary"
              onClick={() => {
                setSuccess(null)
                setFormOpen(true)
              }}
            >
              Add student
            </button>
          )}
        </div>

        {success && (
          <p role="status" className="users-success">
            {success}
          </p>
        )}

        {formOpen && token && (
          <AddUserForm
            token={token}
            onCancel={() => setFormOpen(false)}
            onCreated={handleCreated}
          />
        )}

        <section className="users-card" aria-label="Accounts">
          {list.status === 'loading' && <p className="users-muted">Loading accounts…</p>}
          {list.status === 'error' && (
            <p role="alert" className="users-error">
              {list.message}
            </p>
          )}
          {list.status === 'ready' && list.users.length === 0 && (
            <p className="users-muted">No accounts match.</p>
          )}
          {list.status === 'ready' && list.users.length > 0 && (
            <>
              <p className="users-muted users-count">
                {list.total} {list.total === 1 ? 'account' : 'accounts'}
              </p>
              <div className="users-table-wrapper">
                <table className="users-table">
                  <thead>
                    <tr>
                      <th scope="col">Name</th>
                      <th scope="col">Email</th>
                      <th scope="col">Role</th>
                      <th scope="col">Batch</th>
                    </tr>
                  </thead>
                  <tbody>
                    {list.users.map((u) => (
                      <tr key={u.id}>
                        <td className="users-name">{u.fullName || '—'}</td>
                        <td>{u.email}</td>
                        <td>{u.roles.map(roleLabel).join(', ') || '—'}</td>
                        <td>{u.batchName ?? '—'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </section>
      </div>
    </>
  )
}

const emptyForm = {
  fullName: '',
  email: '',
  role: 'Student',
  batchId: '',
  password: '',
  confirmPassword: '',
}

function AddUserForm({
  token,
  onCancel,
  onCreated,
}: {
  token: string
  onCancel: () => void
  onCreated: (user: UserListItem) => void
}) {
  const [form, setForm] = useState(emptyForm)
  const [batches, setBatches] = useState<Batch[]>([])
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let cancelled = false
    listBatches(token)
      .then((items) => {
        if (!cancelled) setBatches(items)
      })
      .catch(() => {
        if (!cancelled) setFormError('Could not load the batches. Please try again later.')
      })
    return () => {
      cancelled = true
    }
  }, [token])

  const isStudent = form.role === 'Student'

  function set(field: keyof typeof emptyForm, value: string) {
    setForm((f) => ({ ...f, [field]: value }))
    setErrors((e) => ({ ...e, [field]: [] }))
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setFormError(null)

    const local: Record<string, string[]> = {}
    if (!form.fullName.trim()) local.fullName = ['Enter the full name.']
    if (!form.email.trim()) local.email = ['Enter the email address.']
    if (isStudent && !form.batchId) local.batchId = ["Choose the student's batch."]
    if (!form.password) local.password = ['Enter a password.']
    else if (form.password !== form.confirmPassword) {
      local.confirmPassword = ['The passwords do not match.']
    }
    if (Object.keys(local).length > 0) {
      setErrors(local)
      return
    }

    setSaving(true)
    try {
      const user = await createUser(token, {
        fullName: form.fullName.trim(),
        email: form.email.trim(),
        role: form.role,
        batchId: isStudent ? form.batchId : null,
        password: form.password,
      })
      onCreated(user)
    } catch (error) {
      if (error instanceof UsersApiError) {
        setErrors(error.fieldErrors)
        setFormError(error.message)
      } else {
        setFormError('Could not create the account. Please try again later.')
      }
    } finally {
      setSaving(false)
    }
  }

  const invalid = (field: keyof typeof emptyForm) => ({
    id: `user-${field}`,
    'aria-invalid': errors[field]?.length ? true : undefined,
    'aria-describedby': errors[field]?.length
      ? `user-${field}-error`
      : field === 'password' ? 'user-password-hint' : undefined,
  })

  return (
    <section className="users-card users-form-card" aria-labelledby="add-user-title">
      <h2 id="add-user-title" className="users-card-title">
        {isStudent ? 'Add a student' : 'Add an account'}
      </h2>

      {formError && (
        <p role="alert" className="users-error">
          {formError}
        </p>
      )}

      <form className="users-form" onSubmit={handleSubmit} noValidate>
        <Field id="fullName" label="Full name" error={errors.fullName}>
          <input
            value={form.fullName}
            onChange={(e) => set('fullName', e.target.value)}
            autoComplete="off"
            {...invalid('fullName')}
          />
        </Field>

        <Field id="email" label="Email" error={errors.email}>
          <input
            type="email"
            value={form.email}
            onChange={(e) => set('email', e.target.value)}
            autoComplete="off"
            {...invalid('email')}
          />
        </Field>

        <Field id="role" label="Role">
          <select id="user-role" value={form.role} onChange={(e) => set('role', e.target.value)}>
            {roleOptions.map((r) => (
              <option key={r.value} value={r.value}>
                {r.label}
              </option>
            ))}
          </select>
        </Field>

        {isStudent && (
          <Field id="batchId" label="Batch" error={errors.batchId}>
            <select
              value={form.batchId}
              onChange={(e) => set('batchId', e.target.value)}
              {...invalid('batchId')}
            >
              <option value="">Choose a batch</option>
              {batches.map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </select>
          </Field>
        )}

        <Field
          id="password"
          label="Password"
          error={errors.password}
          hint="At least 8 characters, with upper-case and lower-case letters and a number."
        >
          <input
            type="password"
            value={form.password}
            onChange={(e) => set('password', e.target.value)}
            autoComplete="new-password"
            {...invalid('password')}
          />
        </Field>

        <Field id="confirmPassword" label="Confirm password" error={errors.confirmPassword}>
          <input
            type="password"
            value={form.confirmPassword}
            onChange={(e) => set('confirmPassword', e.target.value)}
            autoComplete="new-password"
            {...invalid('confirmPassword')}
          />
        </Field>

        <div className="users-form-actions">
          <button type="button" className="users-secondary" onClick={onCancel}>
            Cancel
          </button>
          <button type="submit" className="users-primary" disabled={saving}>
            {saving ? 'Creating…' : 'Create account'}
          </button>
        </div>
      </form>
    </section>
  )
}

/** A form field: the label names only the control; hint and error sit below it. */
function Field({
  id,
  label,
  error,
  hint,
  children,
}: {
  id: string
  label: string
  error?: string[]
  hint?: string
  children: ReactNode
}) {
  return (
    <div className="users-field">
      <label htmlFor={`user-${id}`}>{label}</label>
      {children}
      {error?.length ? (
        <span id={`user-${id}-error`} className="users-field-error">
          {error.join(' ')}
        </span>
      ) : (
        hint && (
          <span id={`user-${id}-hint`} className="users-hint">
            {hint}
          </span>
        )
      )}
    </div>
  )
}
