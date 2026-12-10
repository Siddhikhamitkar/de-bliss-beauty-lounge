import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError, describeFailure } from '../api/client.ts'
import {
  CAMPAIGN_THEMES,
  CAMPAIGN_TYPES,
  createCampaign,
  fromLocalInput,
  toLocalInput,
  updateCampaign,
} from '../api/marketing.ts'
import type { Campaign, CampaignTheme, CampaignType, SaveCampaignRequest } from '../api/marketing.ts'
import { FieldErrors } from '../components/FieldErrors.tsx'

interface CampaignFormProps {
  initial: Campaign | null
  onSaved: (campaign: Campaign) => void
  onCancel: () => void
}

interface Draft {
  name: string
  type: CampaignType
  description: string
  bannerImageUrl: string
  startsAt: string
  endsAt: string
  theme: CampaignTheme
  showFlashSection: boolean
  showMonthlySection: boolean
  displayOrder: string
}

function toDraft(campaign: Campaign | null): Draft {
  return {
    name: campaign?.name ?? '',
    type: campaign?.type ?? 'Monthly',
    description: campaign?.description ?? '',
    bannerImageUrl: campaign?.bannerImageUrl ?? '',
    startsAt: toLocalInput(campaign?.startsAt ?? null),
    endsAt: toLocalInput(campaign?.endsAt ?? null),
    theme: campaign?.theme ?? 'Signature',
    showFlashSection: campaign?.showFlashSection ?? true,
    showMonthlySection: campaign?.showMonthlySection ?? true,
    displayOrder: String(campaign?.displayOrder ?? 0),
  }
}

/** Create or edit a campaign's own details. Offers are managed separately inside the campaign. */
export function CampaignForm({ initial, onSaved, onCancel }: CampaignFormProps) {
  const [draft, setDraft] = useState<Draft>(() => toDraft(initial))
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [failure, setFailure] = useState<string>()
  const [isSaving, setIsSaving] = useState(false)

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) =>
    setDraft(current => ({ ...current, [key]: value }))

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setFailure(undefined)
    setFieldErrors({})

    const body: SaveCampaignRequest = {
      name: draft.name.trim(),
      type: draft.type,
      description: draft.description.trim() === '' ? null : draft.description.trim(),
      bannerImageUrl: draft.bannerImageUrl.trim() === '' ? null : draft.bannerImageUrl.trim(),
      startsAt: fromLocalInput(draft.startsAt),
      endsAt: fromLocalInput(draft.endsAt),
      theme: draft.theme,
      showFlashSection: draft.showFlashSection,
      showMonthlySection: draft.showMonthlySection,
      displayOrder: Number(draft.displayOrder) || 0,
    }

    setIsSaving(true)
    try {
      onSaved(initial === null ? await createCampaign(body) : await updateCampaign(initial.id, body))
    } catch (error) {
      if (error instanceof ApiError && Object.keys(error.errors).length > 0) {
        setFieldErrors(error.errors)
      } else {
        setFailure(describeFailure(error))
      }
    } finally {
      setIsSaving(false)
    }
  }

  return (
    <form className="form" onSubmit={submit} noValidate aria-label="Campaign details">
      {failure !== undefined && <p className="banner field-wide" role="alert">{failure}</p>}

      <label className="field field-wide">
        <span>Campaign name</span>
        <input value={draft.name} maxLength={200} placeholder="e.g. December Glow" onChange={event => set('name', event.target.value)} />
        <FieldErrors messages={fieldErrors.name} />
      </label>

      <label className="field">
        <span>Type</span>
        <select value={draft.type} onChange={event => set('type', event.target.value as CampaignType)}>
          {CAMPAIGN_TYPES.map(type => (
            <option key={type} value={type}>{type === 'Seasonal' ? 'Custom / Seasonal' : type === 'Monthly' ? 'Static monthly' : 'Flash'}</option>
          ))}
        </select>
        <FieldErrors messages={fieldErrors.type} />
      </label>

      <label className="field">
        <span>Theme</span>
        <select value={draft.theme} onChange={event => set('theme', event.target.value as CampaignTheme)}>
          {CAMPAIGN_THEMES.map(theme => (
            <option key={theme.value} value={theme.value}>{theme.label}</option>
          ))}
        </select>
        <small className="mk-hint">{CAMPAIGN_THEMES.find(theme => theme.value === draft.theme)?.hint}</small>
        <FieldErrors messages={fieldErrors.theme} />
      </label>

      <label className="field">
        <span>Starts</span>
        <input type="datetime-local" value={draft.startsAt} onChange={event => set('startsAt', event.target.value)} />
        <FieldErrors messages={fieldErrors.startsAt} />
      </label>

      <label className="field">
        <span>Ends</span>
        <input type="datetime-local" value={draft.endsAt} onChange={event => set('endsAt', event.target.value)} />
        <FieldErrors messages={fieldErrors.endsAt} />
      </label>

      <label className="field field-wide">
        <span>Description</span>
        <textarea rows={3} maxLength={2000} value={draft.description} onChange={event => set('description', event.target.value)} />
        <FieldErrors messages={fieldErrors.description} />
      </label>

      <label className="field field-wide">
        <span>Banner image address (optional)</span>
        <input
          type="url"
          inputMode="url"
          placeholder="https://…/website-images/offers/december-banner.jpg"
          value={draft.bannerImageUrl}
          onChange={event => set('bannerImageUrl', event.target.value)}
        />
        <small className="mk-hint">Upload the photo to the website photo storage, then paste its https address. Leave blank to use the theme artwork.</small>
        <FieldErrors messages={fieldErrors.bannerImageUrl} />
      </label>

      <label className="checkbox">
        <input type="checkbox" checked={draft.showFlashSection} onChange={event => set('showFlashSection', event.target.checked)} />
        Show the flash offers section
      </label>

      <label className="checkbox">
        <input type="checkbox" checked={draft.showMonthlySection} onChange={event => set('showMonthlySection', event.target.checked)} />
        Show the monthly offers section
      </label>

      <label className="field">
        <span>Display order</span>
        <input type="number" min="0" className="numeric" value={draft.displayOrder} onChange={event => set('displayOrder', event.target.value)} />
      </label>

      <div className="form-actions field-wide">
        <button type="submit" className="button button-primary" disabled={isSaving}>
          {isSaving ? 'Saving…' : initial === null ? 'Create campaign' : 'Save details'}
        </button>
        <button type="button" className="button" onClick={onCancel} disabled={isSaving}>
          Cancel
        </button>
      </div>
    </form>
  )
}
