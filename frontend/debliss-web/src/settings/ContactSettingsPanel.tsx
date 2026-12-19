import { useState } from 'react'
import { ApiError, describeFailure } from '../api/client.ts'
import { getContactSettings, updateContactSettings } from '../api/settings.ts'
import type { ContactSettings } from '../api/settings.ts'
import { ErrorState } from '../components/ErrorState.tsx'
import { FieldErrors } from '../components/FieldErrors.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { useAsync } from '../useAsync.ts'

/**
 * The reception WhatsApp number. The website and app show an "Ask us on
 * WhatsApp" link in the offers section and on fully booked days; leaving the
 * number empty hides those links.
 */
export function ContactSettingsPanel() {
  const settings = useAsync(() => getContactSettings(), [])
  const [number, setNumber] = useState('')
  const [loadedFrom, setLoadedFrom] = useState<ContactSettings>()
  const [saving, setSaving] = useState(false)
  const [failure, setFailure] = useState<string>()
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>()
  const [savedNote, setSavedNote] = useState(false)

  if (settings.data !== undefined && settings.data !== loadedFrom) {
    setLoadedFrom(settings.data)
    setNumber(settings.data.whatsAppNumber ?? '')
  }

  function save() {
    setSaving(true)
    setFailure(undefined)
    setFieldErrors(undefined)
    setSavedNote(false)

    updateContactSettings({ whatsAppNumber: number.trim() === '' ? null : number.trim() })
      .then(() => {
        setSavedNote(true)
        settings.reload()
      })
      .catch((error: unknown) => {
        if (error instanceof ApiError && Object.keys(error.errors).length > 0) {
          setFieldErrors(error.errors)
        } else {
          setFailure(describeFailure(error))
        }
      })
      .finally(() => setSaving(false))
  }

  return (
    <section className="panel" aria-label="Contact settings">
      <div className="panel-header">
        <div>
          <h2>WhatsApp</h2>
          <p className="row-subtext">
            The reception number customers reach from the website and app (offers section and fully booked
            days). Leave it empty to hide the WhatsApp links.
          </p>
        </div>
      </div>

      {settings.failure !== undefined && <ErrorState message={settings.failure} onRetry={settings.reload} />}
      {settings.data === undefined && settings.failure === undefined && <LoadingState label="Loading contact settings…" />}

      {settings.data !== undefined && (
        <div className="settings-form">
          <label className="field">
            <span>WhatsApp number</span>
            <input
              type="tel"
              name="whatsAppNumber"
              placeholder="+971 50 123 4567"
              value={number}
              onChange={event => {
                setNumber(event.target.value)
                setSavedNote(false)
              }}
            />
            <FieldErrors messages={fieldErrors?.['whatsAppNumber']} />
          </label>

          {failure !== undefined && <p className="banner" role="alert">{failure}</p>}

          <div className="settings-actions">
            <button type="button" className="button button-primary" disabled={saving} onClick={save}>
              {saving ? 'Saving…' : 'Save number'}
            </button>
            {savedNote && <span className="row-subtext" role="status">Saved.</span>}
          </div>
        </div>
      )}
    </section>
  )
}
