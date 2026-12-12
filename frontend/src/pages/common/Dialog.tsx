import { useEffect, useId, useRef } from 'react'
import type { ReactNode } from 'react'

interface DialogProps {
  title: string
  description?: string
  /** Called on Escape; the parent closes the dialog by no longer rendering it. */
  onClose: () => void
  children: ReactNode
}

/**
 * The Figma dialog card (for example "Allocate Lecturer" or "Cancel session"): a 640px card
 * over the dimmed page. It opens as a modal when rendered; stop rendering it to close it.
 * Put the buttons in a "coord-dialog-buttons" block, the main one first.
 */
export default function Dialog({ title, description, onClose, children }: DialogProps) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const descriptionId = useId()

  useEffect(() => {
    const dialog = ref.current
    if (dialog && !dialog.open) dialog.showModal()
  }, [])

  return (
    <dialog
      ref={ref}
      className="coord-dialog"
      aria-labelledby={titleId}
      aria-describedby={description ? descriptionId : undefined}
      onCancel={(event) => {
        event.preventDefault()
        onClose()
      }}
    >
      <h2 id={titleId}>{title}</h2>
      {description && (
        <p id={descriptionId} className="coord-dialog-description">
          {description}
        </p>
      )}
      {children}
    </dialog>
  )
}
