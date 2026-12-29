import { useId } from 'react'
import type { ReactNode } from 'react'

interface InputProps {
  id: string
  'aria-required': boolean
  'aria-invalid': boolean
  'aria-describedby': string | undefined
}

interface FieldProps {
  label: string
  required?: boolean
  error?: string
  /** Wrapper class: "coord-field" (app pages) or "auth-simple-field" (sign-in pages). */
  className?: string
  errorClassName?: string
  /** Renders the input with the id and ARIA attributes it needs. */
  children: (input: InputProps) => ReactNode
}

/**
 * A label, its input and the input's error message. The message is linked with
 * aria-describedby instead of sitting inside the label, so it does not become part of the
 * field's name.
 */
export default function Field({
  label,
  required = false,
  error,
  className = 'coord-field',
  errorClassName = 'coord-field-error',
  children,
}: FieldProps) {
  const id = useId()
  const errorId = `${id}-error`

  return (
    <div className={className}>
      <label className={required ? 'required-label' : undefined} htmlFor={id}>{label}</label>
      {children({ id, 'aria-required': required, 'aria-invalid': Boolean(error), 'aria-describedby': error ? errorId : undefined })}
      {error && (
        <span id={errorId} className={errorClassName}>
          {error}
        </span>
      )}
    </div>
  )
}
