import { useEffect } from 'react'
import type { ReactNode } from 'react'

interface DetailDrawerProps {
  /** Names the dialog for assistive technology, e.g. "Customer details". */
  label: string
  onClose: () => void
  /** Extra class on the panel, for record-specific layout adjustments. */
  panelClassName?: string
  children: ReactNode
}

/**
 * The shared LIST → RECORD pattern: a right-hand panel over the still-visible
 * list. Escape closes it, except while a field is being edited or another
 * dialog is stacked on top — both keep their own Escape semantics.
 */
export function DetailDrawer({
  label,
  onClose,
  panelClassName,
  children,
}: DetailDrawerProps) {
  useEffect(() => {
    function handleKeyDown(event: KeyboardEvent) {
      if (event.key !== 'Escape') {
        return
      }

      const target = event.target
      const isEditing =
        target instanceof HTMLElement &&
        (target.isContentEditable || target.closest('input, textarea, select') !== null)

      if (isEditing || document.querySelector('.dialog-backdrop') !== null) {
        return
      }

      onClose()
    }

    document.addEventListener('keydown', handleKeyDown)
    return () => document.removeEventListener('keydown', handleKeyDown)
  }, [onClose])

  return (
    <div className="drawer-backdrop" onClick={onClose}>
      <aside
        className={panelClassName === undefined ? 'drawer' : `drawer ${panelClassName}`}
        role="dialog"
        aria-modal="true"
        aria-label={label}
        onClick={event => event.stopPropagation()}
      >
        {/* Floats just outside the panel's left edge, clear of the header. */}
        <button type="button" className="drawer-float-close" onClick={onClose} aria-label="Close">
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" /></svg>
        </button>
        <div className="drawer-panel">{children}</div>
      </aside>
    </div>
  )
}

interface DrawerHeaderProps {
  title: string
  subtitle?: ReactNode
  avatar?: ReactNode
  actions?: ReactNode
  menu?: ReactNode
}

/** Title block plus the record's actions; stays pinned while content scrolls. */
export function DrawerHeader({
  title,
  subtitle,
  avatar,
  actions,
  menu,
}: DrawerHeaderProps) {
  return (
    <header className="drawer-header">
      <div className="drawer-head-top">
        {avatar}
        <div className="drawer-head-text">
          <h3>{title}</h3>
          {subtitle !== undefined && <div className="drawer-head-sub">{subtitle}</div>}
        </div>
      </div>
      {(actions !== undefined || menu !== undefined) && (
        <DrawerActions>
          {actions}
          {menu}
        </DrawerActions>
      )}
    </header>
  )
}

/** Horizontal strip for a record's header actions. */
function DrawerActions({ children }: { children: ReactNode }) {
  return <div className="drawer-actions">{children}</div>
}
