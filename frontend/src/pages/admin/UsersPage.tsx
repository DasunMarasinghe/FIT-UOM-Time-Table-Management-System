import Pagination, { PAGE_SIZE } from '../../components/common/Pagination'
import { useEffect, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import { useAuth } from '../../auth/useAuth'
import Dialog from '../../components/common/Dialog'
import PageHeader from '../../components/layout/PageHeader'
import {
  UsersApiError,
  createUser,
  deleteUser,
  linkLecturer,
  listBatches,
  listUsers,
  setUserActive,
  updateUser,
} from '../../services/usersService'
import type { Batch, UserListItem } from '../../services/usersService'
import { listLecturers } from '../../services/academicService'
import type { Lecturer } from '../../services/academicService'
import { EMAIL_DOMAIN, missesBatchYear, suggestStudentEmail } from './studentEmail'
import '../coordinator/CoordinatorPages.css'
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

/** Students and student representatives belong to a batch and have an index number. */
const isStudentRole = (role: string) => role === 'Student' || role === 'StudentRep'

const roleGroups = [
  { label: 'Student account', roles: roleOptions.filter((r) => isStudentRole(r.value)) },
  { label: 'Staff account', roles: roleOptions.filter((r) => !isStudentRole(r.value)) },
]

/**
 * Ticks or unticks a role. Student and staff roles cannot be mixed, so ticking one kind clears
 * the other; a representative is always a student too.
 */
function toggleRole(roles: string[], role: string) {
  if (roles.includes(role)) return role === 'Student' ? [] : roles.filter((r) => r !== role)
  const sameKind = roles.filter((r) => isStudentRole(r) === isStudentRole(role))
  return [...new Set([...sameKind, role, ...(role === 'StudentRep' ? ['Student'] : [])])]
}

/** The page's form: closed, adding an account, or editing one. */
type FormState = { user?: UserListItem } | null

type Confirmation = { action: 'deactivate' | 'delete'; user: UserListItem }

type ListState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; users: UserListItem[]; total: number }

export default function UsersPage() {
  const { token, user: me } = useAuth()
  const [page, setPage] = useState(1)
  const [sort, setSort] = useState('name')
  const [roleFilter, setRoleFilter] = useState('')
  const [search, setSearch] = useState('')
  const [list, setList] = useState<ListState>({ status: 'loading' })
  const [reload, setReload] = useState(0)
  const [form, setForm] = useState<FormState>(null)
  const [confirming, setConfirming] = useState<Confirmation | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [success, setSuccess] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    let cancelled = false

    // Wait a moment while the admin is typing in the search box.
    const timer = setTimeout(() => {
      listUsers(token, { role: roleFilter, search, page, pageSize: PAGE_SIZE, sort })
        .then(({ items, total }) => {
          if (cancelled) return
          const last = Math.max(1, Math.ceil(total / PAGE_SIZE))
          if (page > last) setPage(last)
          else setList({ status: 'ready', users: items, total })
        })
        .catch((error: Error) => {
          if (!cancelled) setList({ status: 'error', message: error.message })
        })
    }, 250)

    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [token, roleFilter, search, reload, page, sort])

  function changePage(next: number) {
    setList({ status: 'loading' })
    setPage(next)
  }

  function open(next: FormState) {
    setSuccess(null)
    setError(null)
    setForm(next)
  }

  function done(message: string) {
    setForm(null)
    setConfirming(null)
    setError(null)
    setSuccess(message)
    setReload((n) => n + 1)
  }

  async function reactivate(user: UserListItem) {
    setSuccess(null)
    setError(null)
    try {
      await setUserActive(token!, user.id, true)
      done(`${user.fullName} can sign in again.`)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <>
      <PageHeader title="Users & Access" subtitle="Create and manage accounts, and see who can sign in" />

      <div className="page-body users-page">
        <div className="users-toolbar">
          <div className="users-filters">
            <label>
              <span>Role</span>
              <select value={roleFilter} onChange={(e) => { setRoleFilter(e.target.value); setPage(1) }}>
                <option value="">All roles</option>
                {roleOptions.map((r) => (
                  <option key={r.value} value={r.value}>
                    {r.label}
                  </option>
                ))}
              </select>
            </label>
            <label>
              <span>Sort by</span>
              <select value={sort} onChange={(e) => { setSort(e.target.value); setPage(1) }}>
                <option value="name">Name (A to Z)</option>
                <option value="name-desc">Name (Z to A)</option>
                <option value="index">Index number</option>
                <option value="batch">Batch</option>
                <option value="email">Email</option>
                <option value="status">Active first</option>
              </select>
            </label>
            <label>
              <span>Search</span>
              <input
                type="search"
                placeholder="Name, email or index no."
                value={search}
                onChange={(e) => { setSearch(e.target.value); setPage(1) }}
              />
            </label>
          </div>

          {!form && (
            <button
              type="button"
              className="users-primary"
              onClick={() => open({})}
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

        {error && (
          <p role="alert" className="users-error users-action-error">
            {error}
          </p>
        )}

        {form && token && (
          <UserForm
            key={form.user?.id ?? 'new'}
            token={token}
            user={form.user}
            isMe={form.user !== undefined && form.user.id === me?.id}
            onCancel={() => setForm(null)}
            onSaved={(user) =>
              done(
                form.user
                  ? `${user.fullName} is updated.`
                  : `${user.fullName} can now sign in with ${user.email}.`,
              )
            }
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
                      <th scope="col">Roles</th>
                      <th scope="col">Batch</th>
                      <th scope="col">Index no.</th>
                      <th scope="col">Status</th>
                      <th scope="col">Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {list.users.map((u) => (
                      <tr key={u.id}>
                        <td className="users-name">{u.fullName || '—'}</td>
                        <td>{u.email}</td>
                        <td>{u.roles.map(roleLabel).join(', ') || '—'}</td>
                        <td>{u.batchName ?? '—'}</td>
                        <td>{u.indexNumber ?? '—'}</td>
                        <td>
                          <span className={u.isActive ? 'coord-badge coord-badge-ok' : 'coord-badge'}>
                            {u.isActive ? 'Active' : 'Deactivated'}
                          </span>
                        </td>
                        <td>
                          <div className="users-actions">
                            <button
                              type="button"
                              className="coord-link-button"
                              aria-label={`Edit ${u.fullName}`}
                              onClick={() => open({ user: u })}
                            >
                              Edit
                            </button>
                            {/* You cannot take away your own access. */}
                            {u.id !== me?.id && (
                              <>
                                {u.isActive ? (
                                  <button
                                    type="button"
                                    className="coord-link-button"
                                    aria-label={`Deactivate ${u.fullName}`}
                                    onClick={() => setConfirming({ action: 'deactivate', user: u })}
                                  >
                                    Deactivate
                                  </button>
                                ) : (
                                  <button
                                    type="button"
                                    className="coord-link-button"
                                    aria-label={`Reactivate ${u.fullName}`}
                                    onClick={() => void reactivate(u)}
                                  >
                                    Reactivate
                                  </button>
                                )}
                                <button
                                  type="button"
                                  className="coord-link-button users-delete"
                                  aria-label={`Delete ${u.fullName}`}
                                  onClick={() => setConfirming({ action: 'delete', user: u })}
                                >
                                  Delete
                                </button>
                              </>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <Pagination label="Account pages" total={list.total} page={page} onChange={changePage} />
            </>
          )}
        </section>

        {confirming && token && (
          <ConfirmDialog
            token={token}
            confirmation={confirming}
            onDone={done}
            onClose={() => setConfirming(null)}
          />
        )}
      </div>
    </>
  )
}

/** Asks before an account is deactivated or deleted. */
function ConfirmDialog({
  token,
  confirmation: { action, user },
  onDone,
  onClose,
}: {
  token: string
  confirmation: Confirmation
  onDone: (message: string) => void
  onClose: () => void
}) {
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const deleting = action === 'delete'

  async function confirm() {
    setBusy(true)
    setError(null)
    try {
      if (deleting) await deleteUser(token, user.id)
      else await setUserActive(token, user.id, false)
      onDone(deleting ? `${user.fullName}'s account is deleted.` : `${user.fullName} can no longer sign in.`)
    } catch (e) {
      setBusy(false)
      setError((e as Error).message)
    }
  }

  return (
    <Dialog
      title={deleting ? 'Delete account' : 'Deactivate account'}
      description={
        deleting
          ? `Delete the account of ${user.fullName} (${user.email})? This cannot be undone.`
          : `${user.fullName} (${user.email}) will be signed out and cannot sign in until you reactivate the account.`
      }
      onClose={onClose}
    >
      {error && (
        <p role="alert" className="coord-error">
          {error}
        </p>
      )}
      <div className="coord-dialog-buttons">
        <button type="button" className="coord-button-danger" disabled={busy} onClick={() => void confirm()}>
          {deleting ? 'Delete account' : 'Deactivate account'}
        </button>
        <button type="button" className="coord-button" onClick={onClose}>
          Cancel
        </button>
      </div>
    </Dialog>
  )
}

/** Same rule as the API: six digits and a letter. */
const indexNumberPattern = /^\d{6}[A-Z]$/

const emptyForm = {
  fullName: '',
  email: '',
  batchId: '',
  indexNumber: '',
  lecturerId: '',
  password: '',
  confirmPassword: '',
}

/** Adds an account, or edits one. The email and password are only set when it is created. */
function UserForm({
  token,
  user,
  isMe,
  onCancel,
  onSaved,
}: {
  token: string
  /** Set when editing. */
  user?: UserListItem
  /** Editing your own account: you stay an administrator, so you cannot lose your access. */
  isMe: boolean
  onCancel: () => void
  onSaved: (user: UserListItem) => void
}) {
  const [form, setForm] = useState(
    user
      ? {
          ...emptyForm,
          fullName: user.fullName,
          email: user.email,
          lecturerId: user.lecturerId ?? '',
          batchId: user.batchId ?? '',
          indexNumber: user.indexNumber ?? '',
        }
      : emptyForm,
  )
  const [roles, setRoles] = useState<string[]>(user ? user.roles : ['Student'])
  const [batches, setBatches] = useState<Batch[]>([])
  const [lecturers, setLecturers] = useState<Lecturer[]>([])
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

  const isStudent = roles.some(isStudentRole)
  const isLecturer = roles.includes('Lecturer')

  useEffect(() => {
    if (!isLecturer) return
    let cancelled = false
    listLecturers(token)
      .then((items) => {
        if (!cancelled) setLecturers(items)
      })
      .catch(() => {
        if (!cancelled) setFormError('Could not load the lecturer records. Please try again later.')
      })
    return () => {
      cancelled = true
    }
  }, [token, isLecturer])

  // Records that already have an account cannot be chosen, except this account's own.
  const freeLecturers = lecturers.filter((l) => !l.userId || l.userId === user?.id)

  const intakeYear = isStudent ? batches.find((b) => b.id === form.batchId)?.intakeYear : undefined
  const suggestedEmail = !user && intakeYear ? suggestStudentEmail(form.fullName, intakeYear) : null
  const wrongYear = !user && intakeYear !== undefined && missesBatchYear(form.email, intakeYear)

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
    else if (!user && !form.email.trim().toLowerCase().endsWith(`@${EMAIL_DOMAIN}`)) {
      local.email = [`Use the university email address, ending with @${EMAIL_DOMAIN}.`]
    }
    if (roles.length === 0) local.roles = ['Choose at least one role.']
    if (isStudent && !form.batchId) local.batchId = ["Choose the student's batch."]
    if (isStudent && form.indexNumber.trim() && !indexNumberPattern.test(form.indexNumber.trim())) {
      local.indexNumber = ['Use six digits and a letter.']
    }
    if (!user) {
      if (!form.password) local.password = ['Enter a password.']
      else if (form.password !== form.confirmPassword) {
        local.confirmPassword = ['The passwords do not match.']
      }
    }
    if (Object.keys(local).length > 0) {
      setErrors(local)
      return
    }

    setSaving(true)
    try {
      const details = {
        fullName: form.fullName.trim(),
        roles,
        batchId: isStudent ? form.batchId : null,
        indexNumber: isStudent ? form.indexNumber.trim() || null : null,
      }
      const lecturerId = isLecturer ? form.lecturerId || null : null
      if (!user) {
        onSaved(
          await createUser(token, { ...details, lecturerId, email: form.email.trim(), password: form.password }),
        )
        return
      }

      const saved = await updateUser(token, user.id, details)
      onSaved(
        isLecturer && lecturerId !== (user.lecturerId ?? null)
          ? await linkLecturer(token, user.id, lecturerId)
          : saved,
      )
    } catch (error) {
      if (error instanceof UsersApiError) {
        setErrors(error.fieldErrors)
        setFormError(error.message)
      } else {
        setFormError('Could not save the account. Please try again later.')
      }
    } finally {
      setSaving(false)
    }
  }

  const hinted = ['password', 'indexNumber', 'lecturerId']

  const invalid = (field: keyof typeof emptyForm) => ({
    id: `user-${field}`,
    'aria-required': field !== 'indexNumber' && field !== 'lecturerId' && !(user && field === 'email'),
    'aria-invalid': errors[field]?.length ? true : undefined,
    'aria-describedby': errors[field]?.length
      ? `user-${field}-error`
      : hinted.includes(field) || (field === 'email' && wrongYear) ? `user-${field}-hint` : undefined,
  })

  return (
    <section className="users-card users-form-card" aria-labelledby="add-user-title">
      <h2 id="add-user-title" className="users-card-title">
        {user ? `Edit ${user.fullName}` : roles.join() === 'Student' ? 'Add a student' : 'Add an account'}
      </h2>

      {formError && (
        <p role="alert" className="users-error">
          {formError}
        </p>
      )}

      <p className="users-muted">Fields marked * are required.</p>
      <form className="users-form" onSubmit={handleSubmit} noValidate>
        <Field id="fullName" label="Full name" error={errors.fullName}>
          <input
            value={form.fullName}
            onChange={(e) => set('fullName', e.target.value)}
            autoComplete="off"
            {...invalid('fullName')}
          />
        </Field>

        <Field
          id="email"
          label="Email"
          error={errors.email}
          hint={wrongYear ? `Student addresses usually end with the batch year (${intakeYear}). Please check it.` : undefined}
        >
          <input
            type="email"
            value={form.email}
            onChange={(e) => set('email', e.target.value)}
            autoComplete="off"
            disabled={Boolean(user)}
            {...invalid('email')}
          />
          {suggestedEmail && suggestedEmail !== form.email.trim() && (
            <button type="button" className="users-suggestion" onClick={() => set('email', suggestedEmail)}>
              Use {suggestedEmail}
            </button>
          )}
        </Field>

        <fieldset className="users-roles" aria-describedby={errors.roles?.length ? 'user-roles-error' : 'user-roles-hint'}>
          <legend className="required-label">Roles</legend>
          {roleGroups.map((group) => (
            <div key={group.label} className="users-role-group">
              <span className="users-role-group-title">{group.label}</span>
              {group.roles.map((r) => (
                <label key={r.value}>
                  <input
                    type="checkbox"
                    checked={roles.includes(r.value)}
                    // Ticking a student role would clear your own administrator role.
                    disabled={isMe && (r.value === 'Admin' || isStudentRole(r.value))}
                    onChange={() => {
                      setRoles(toggleRole(roles, r.value))
                      setErrors((e) => ({ ...e, roles: [] }))
                    }}
                  />
                  {r.label}
                </label>
              ))}
            </div>
          ))}
          {errors.roles?.length ? (
            <span id="user-roles-error" className="users-field-error">
              {errors.roles.join(' ')}
            </span>
          ) : (
            <span id="user-roles-hint" className="users-hint">
              Staff can have several roles. Student and staff roles cannot be mixed.
            </span>
          )}
        </fieldset>

        {isLecturer && (
          <Field
            id="lecturerId"
            label="Lecturer record"
            error={errors.lecturerId}
            hint="Links the account to the person's classes. Without it they see no timetable."
          >
            <select value={form.lecturerId} onChange={(e) => set('lecturerId', e.target.value)} {...invalid('lecturerId')}>
              <option value="">Not linked</option>
              {freeLecturers.map((l) => (
                <option key={l.id} value={l.id}>
                  {`${l.title} ${l.fullName}`.trim()}
                </option>
              ))}
            </select>
          </Field>
        )}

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

        {isStudent && (
          <Field
            id="indexNumber"
            label="Index number"
            error={errors.indexNumber}
            hint="Optional. Use six digits followed by a letter for CA exam seating."
          >
            <input
              value={form.indexNumber}
              onChange={(e) => set('indexNumber', e.target.value.toUpperCase())}
              autoComplete="off"
              {...invalid('indexNumber')}
            />
          </Field>
        )}

        {!user && (
          <>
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
          </>
        )}

        <div className="users-form-actions">
          <button type="button" className="users-secondary" onClick={onCancel}>
            Cancel
          </button>
          <button type="submit" className="users-primary" disabled={saving}>
            {user ? (saving ? 'Saving…' : 'Save changes') : saving ? 'Creating…' : 'Create account'}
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
