import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError, describeFailure } from '../api/client.ts'
import { disableStaffAppAccess, getStaffAppAccess, saveStaffAppAccess } from '../api/staff.ts'
import type { StaffAppAccess } from '../api/contracts.ts'
import { formatDateTime } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { ConfirmationDialog } from '../components/ConfirmationDialog.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { FieldErrors } from '../components/FieldErrors.tsx'
import { LoadingState } from '../components/LoadingState.tsx'

/** No look-alike characters, so it can be read out or copied by hand. */
const PASSWORD_LETTERS = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789'

function suggestPassword(): string {
  const values = crypto.getRandomValues(new Uint32Array(12))

  return Array.from(values, value => PASSWORD_LETTERS[value % PASSWORD_LETTERS.length]).join('')
}

/**
 * The member's staff-app login. The owner sets the email and a temporary
 * password here and passes them on; the member can change the password in the
 * app. This is also how a forgotten password is fixed.
 */
export function AppLoginSection({ staffId, defaultEmail }: { staffId: string; defaultEmail: string | null }) {
  const access = useAsync(() => getStaffAppAccess(staffId), [staffId])
  const [isEditing, setIsEditing] = useState(false)
  const [isConfirming, setIsConfirming] = useState(false)
  const [isBusy, setIsBusy] = useState(false)
  const [failure, setFailure] = useState<string>()
  const [handover, setHandover] = useState<{ email: string; password: string }>()

  function turnOff() {
    setIsBusy(true)
    setFailure(undefined)

    disableStaffAppAccess(staffId)
      .then(() => {
        setHandover(undefined)
        access.reload()
      })
      .catch((error: unknown) => setFailure(describeFailure(error)))
      .finally(() => {
        setIsBusy(false)
        setIsConfirming(false)
      })
  }

  function renderAccess(data: StaffAppAccess) {
    if (isEditing) {
      return (
        <AppLoginForm
          staffId={staffId}
          initialEmail={data.email ?? defaultEmail ?? ''}
          submitLabel={data.hasLogin ? 'Save new password' : 'Create login'}
          onCancel={() => setIsEditing(false)}
          onSaved={(email, password) => {
            setHandover({ email, password })
            setIsEditing(false)
            access.reload()
          }}
        />
      )
    }

    return (
      <>
        {handover !== undefined && (
          <div className="app-login-handover" role="status">
            <strong>Login ready. Share these with them now:</strong>
            <dl className="kv-grid">
              <dt>Email</dt>
              <dd>{handover.email}</dd>
              <dt>Password</dt>
              <dd><code>{handover.password}</code></dd>
            </dl>
            <p>The password is not shown again. They can change it in the app under Profile.</p>
          </div>
        )}

        {data.hasLogin ? (
          <dl className="kv-grid">
            <dt>Status</dt>
            <dd>
              <span className={data.isEnabled ? 'pill pill-active' : 'pill pill-inactive'}>
                {data.isEnabled ? 'Can sign in' : 'Switched off'}
              </span>
            </dd>
            <dt>Email</dt>
            <dd>{data.email ?? '—'}</dd>
            <dt>Last sign-in</dt>
            <dd>{data.lastLoginAt === null ? 'Not yet' : formatDateTime(data.lastLoginAt)}</dd>
          </dl>
        ) : (
          <p>This team member cannot use the staff app yet. Create a login to give them access.</p>
        )}

        <div className="form-actions">
          <button
            type="button"
            className="button button-primary"
            onClick={() => {
              setFailure(undefined)
              setIsEditing(true)
            }}
          >
            {!data.hasLogin ? 'Create app login' : data.isEnabled ? 'Reset password' : 'Switch back on'}
          </button>
          {data.hasLogin && data.isEnabled && (
            <button type="button" className="button" onClick={() => setIsConfirming(true)}>
              Switch off
            </button>
          )}
        </div>
      </>
    )
  }

  return (
    <section className="tab-section" aria-label="App login">
      <div className="tab-section-head">
        <h4>Staff app login</h4>
      </div>

      {failure !== undefined && <p className="banner" role="alert">{failure}</p>}
      {access.failure !== undefined && <ErrorState message={access.failure} onRetry={access.reload} />}
      {access.failure === undefined && access.data === undefined && <LoadingState label="Loading app login…" />}
      {access.failure === undefined && access.data !== undefined && renderAccess(access.data)}

      {isConfirming && (
        <ConfirmationDialog
          title="Switch off app login"
          confirmLabel="Switch off"
          busy={isBusy}
          onConfirm={turnOff}
          onCancel={() => setIsConfirming(false)}
        >
          They will be signed out of the staff app straight away. You can switch it back on later.
        </ConfirmationDialog>
      )}
    </section>
  )
}

function AppLoginForm({
  staffId,
  initialEmail,
  submitLabel,
  onCancel,
  onSaved,
}: {
  staffId: string
  initialEmail: string
  submitLabel: string
  onCancel: () => void
  onSaved: (email: string, password: string) => void
}) {
  const [email, setEmail] = useState(initialEmail)
  const [password, setPassword] = useState(suggestPassword)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [failure, setFailure] = useState<string>()
  const [isSaving, setIsSaving] = useState(false)

  function submit(event: FormEvent) {
    event.preventDefault()
    setIsSaving(true)
    setErrors({})
    setFailure(undefined)

    saveStaffAppAccess(staffId, { email, password })
      .then(saved => onSaved(saved.email ?? email, password))
      .catch((error: unknown) => {
        if (error instanceof ApiError && Object.keys(error.errors).length > 0) {
          setErrors(error.errors)
        } else {
          setFailure(describeFailure(error))
        }
        setIsSaving(false)
      })
  }

  return (
    <form className="form" onSubmit={submit} noValidate>
      {failure !== undefined && <p className="banner" role="alert">{failure}</p>}

      <label className="field">
        Sign-in email
        <input type="email" value={email} autoComplete="off" onChange={event => setEmail(event.target.value)} />
        <FieldErrors messages={errors.email} />
      </label>

      <label className="field">
        Temporary password
        <input type="text" value={password} autoComplete="off" onChange={event => setPassword(event.target.value)} />
        <FieldErrors messages={errors.password} />
      </label>

      <div className="form-actions">
        <button type="button" className="button" onClick={() => setPassword(suggestPassword())}>
          Suggest another
        </button>
        <button type="button" className="button" onClick={onCancel} disabled={isSaving}>
          Cancel
        </button>
        <button type="submit" className="button button-primary" disabled={isSaving}>
          {isSaving ? 'Saving…' : submitLabel}
        </button>
      </div>
    </form>
  )
}
