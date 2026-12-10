import { useState } from 'react'
import type { FormEvent } from 'react'
import { getService } from '../api/catalogue.ts'
import { ApiError, describeFailure } from '../api/client.ts'
import type { ServiceSummary } from '../api/contracts.ts'
import {
  WEEKDAYS,
  addOffer,
  fromLocalInput,
  toLocalInput,
  updateOffer,
} from '../api/marketing.ts'
import type {
  Campaign,
  CampaignOffer,
  OfferAvailabilityMode,
  OfferSection,
  SaveOfferRequest,
} from '../api/marketing.ts'
import { FieldErrors } from '../components/FieldErrors.tsx'
import { formatDuration, formatPrice } from '../format.ts'
import { useAsync } from '../useAsync.ts'

interface OfferFormProps {
  campaignId: string
  offer: CampaignOffer | null
  section: OfferSection
  services: ServiceSummary[]
  onSaved: (campaign: Campaign) => void
  onRemove?: () => void
  onCancel: () => void
}

interface Draft {
  section: OfferSection
  serviceId: string
  title: string
  description: string
  imageUrl: string
  originalPrice: string
  promoPrice: string
  validFrom: string
  validUntil: string
  bookingClosesAt: string
  totalSlots: string
  maxBookingsPerDay: string
  eligibleDays: string[]
  windowStart: string
  windowEnd: string
  minimumNoticeHours: string
  availabilityMode: OfferAvailabilityMode
  terms: string
  displayOrder: string
  isPaused: boolean
  staffIds: string[]
  dates: string[]
  reservedSlots: { startsAt: string; staffId: string }[]
}

const WEEKDAYS_MON_FRI = WEEKDAYS.slice(0, 5)

function toDraft(offer: CampaignOffer | null, section: OfferSection): Draft {
  if (offer === null) {
    return {
      section,
      serviceId: '',
      title: '',
      description: '',
      imageUrl: '',
      originalPrice: '',
      promoPrice: '',
      validFrom: '',
      validUntil: '',
      bookingClosesAt: '',
      totalSlots: section === 'Flash' ? '20' : '',
      maxBookingsPerDay: '',
      eligibleDays: section === 'Flash' ? [...WEEKDAYS_MON_FRI] : [...WEEKDAYS],
      windowStart: section === 'Flash' ? '10:00' : '',
      windowEnd: section === 'Flash' ? '17:00' : '',
      minimumNoticeHours: '2',
      availabilityMode: 'Automatic',
      terms: '',
      displayOrder: '0',
      isPaused: false,
      staffIds: [],
      dates: [],
      reservedSlots: [],
    }
  }

  return {
    section: offer.section,
    serviceId: offer.serviceId,
    title: offer.title,
    description: offer.description ?? '',
    imageUrl: offer.imageUrl ?? '',
    originalPrice: offer.originalPrice === null ? '' : String(offer.originalPrice),
    promoPrice: String(offer.promoPrice),
    validFrom: toLocalInput(offer.validFrom),
    validUntil: toLocalInput(offer.validUntil),
    bookingClosesAt: toLocalInput(offer.bookingClosesAt),
    totalSlots: offer.totalSlots === null ? '' : String(offer.totalSlots),
    maxBookingsPerDay: offer.maxBookingsPerDay === null ? '' : String(offer.maxBookingsPerDay),
    eligibleDays: offer.eligibleDays,
    windowStart: offer.windowStart ?? '',
    windowEnd: offer.windowEnd ?? '',
    minimumNoticeHours: String(Math.round((offer.minimumNoticeMinutes / 60) * 100) / 100),
    availabilityMode: offer.availabilityMode,
    terms: offer.terms ?? '',
    displayOrder: String(offer.displayOrder),
    isPaused: offer.isPaused,
    staffIds: offer.staffIds,
    dates: offer.dates,
    reservedSlots: offer.reservedSlots.map(slot => ({ startsAt: toLocalInput(slot.startsAt), staffId: slot.staffId ?? '' })),
  }
}

function numberOrNull(value: string): number | null {
  if (value.trim() === '') {
    return null
  }

  const parsed = Number(value)

  return Number.isFinite(parsed) ? parsed : null
}

/**
 * One offer: what is sold, at what price, and exactly when it can be booked.
 * Every rule here is enforced again by the server when a customer books.
 */
export function OfferForm({ campaignId, offer, section, services, onSaved, onRemove, onCancel }: OfferFormProps) {
  const [draft, setDraft] = useState<Draft>(() => toDraft(offer, section))
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [failure, setFailure] = useState<string>()
  const [isSaving, setIsSaving] = useState(false)
  const [newDate, setNewDate] = useState('')

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) =>
    setDraft(current => ({ ...current, [key]: value }))

  const service = services.find(candidate => candidate.id === draft.serviceId)
  const qualified = useAsync(
    () => (draft.serviceId === '' ? Promise.resolve(null) : getService(draft.serviceId)),
    [draft.serviceId],
  )
  const therapists = (qualified.data?.eligibleStaff ?? []).filter(member => member.isActive)

  const promo = numberOrNull(draft.promoPrice)
  const original = numberOrNull(draft.originalPrice)
  const percent =
    promo !== null && original !== null && original > 0 && promo < original
      ? Math.round(((original - promo) / original) * 100)
      : null

  const chooseService = (serviceId: string) => {
    const chosen = services.find(candidate => candidate.id === serviceId)

    setDraft(current => ({
      ...current,
      serviceId,
      staffIds: [],
      title: current.title === '' && chosen !== undefined ? chosen.name : current.title,
      originalPrice: current.originalPrice === '' && chosen !== undefined ? String(chosen.price) : current.originalPrice,
    }))
  }

  const toggle = (list: string[], value: string) =>
    list.includes(value) ? list.filter(item => item !== value) : [...list, value]

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setFailure(undefined)
    setFieldErrors({})

    const body: SaveOfferRequest = {
      section: draft.section,
      serviceId: draft.serviceId === '' ? null : draft.serviceId,
      title: draft.title.trim(),
      description: draft.description.trim() === '' ? null : draft.description.trim(),
      imageUrl: draft.imageUrl.trim() === '' ? null : draft.imageUrl.trim(),
      originalPrice: original,
      promoPrice: promo,
      validFrom: fromLocalInput(draft.validFrom),
      validUntil: fromLocalInput(draft.validUntil),
      bookingClosesAt: fromLocalInput(draft.bookingClosesAt),
      totalSlots: numberOrNull(draft.totalSlots),
      maxBookingsPerDay: numberOrNull(draft.maxBookingsPerDay),
      eligibleDays: draft.eligibleDays,
      windowStart: draft.windowStart === '' ? null : draft.windowStart,
      windowEnd: draft.windowEnd === '' ? null : draft.windowEnd,
      minimumNoticeMinutes: Math.round((numberOrNull(draft.minimumNoticeHours) ?? 0) * 60),
      availabilityMode: draft.availabilityMode,
      terms: draft.terms.trim() === '' ? null : draft.terms.trim(),
      displayOrder: numberOrNull(draft.displayOrder) ?? 0,
      isPaused: draft.isPaused,
      staffIds: draft.staffIds,
      dates: draft.dates,
      reservedSlots: draft.availabilityMode === 'Manual'
        ? draft.reservedSlots
            .filter(slot => slot.startsAt !== '')
            .map(slot => ({ startsAt: fromLocalInput(slot.startsAt)!, staffId: slot.staffId === '' ? null : slot.staffId }))
        : [],
    }

    if (body.eligibleDays.length === 0) {
      setFieldErrors({ eligibleDays: ['Choose at least one day.'] })
      return
    }

    setIsSaving(true)
    try {
      onSaved(offer === null ? await addOffer(campaignId, body) : await updateOffer(campaignId, offer.id, body))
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
    <form className="form mk-offer-form" onSubmit={submit} noValidate aria-label="Offer details">
      {failure !== undefined && <p className="banner field-wide" role="alert">{failure}</p>}

      <fieldset className="field field-wide mk-segment">
        <legend>Section</legend>
        {(['Flash', 'Monthly'] as const).map(value => (
          <label key={value} className="checkbox">
            <input type="radio" name="section" checked={draft.section === value} onChange={() => set('section', value)} />
            {value === 'Flash' ? 'Flash / limited-time (top, with countdown and slots)' : 'Monthly (below, no countdown)'}
          </label>
        ))}
      </fieldset>

      <label className="field field-wide">
        <span>Service</span>
        <select value={draft.serviceId} onChange={event => chooseService(event.target.value)}>
          <option value="">Choose a service…</option>
          {services.map(candidate => (
            <option key={candidate.id} value={candidate.id}>
              {candidate.name} · {formatDuration(candidate.durationMinutes)} · {formatPrice(candidate.price)}
            </option>
          ))}
        </select>
        {service !== undefined && (
          <small className="mk-hint">Takes {formatDuration(service.durationMinutes)} — only gaps that fit the whole treatment are offered.</small>
        )}
        <FieldErrors messages={fieldErrors.serviceId} />
      </label>

      <label className="field field-wide">
        <span>Offer title</span>
        <input value={draft.title} maxLength={200} onChange={event => set('title', event.target.value)} />
        <FieldErrors messages={fieldErrors.title} />
      </label>

      <label className="field field-wide">
        <span>Description</span>
        <textarea rows={2} maxLength={2000} value={draft.description} onChange={event => set('description', event.target.value)} />
        <FieldErrors messages={fieldErrors.description} />
      </label>

      <label className="field field-wide">
        <span>Image address (optional)</span>
        <input type="url" inputMode="url" placeholder="https://…/website-images/offers/blowout.jpg" value={draft.imageUrl} onChange={event => set('imageUrl', event.target.value)} />
        <small className="mk-hint">Blank uses the service's own photo.</small>
        <FieldErrors messages={fieldErrors.imageUrl} />
      </label>

      <label className="field">
        <span>Original price (AED)</span>
        <input type="number" min="0" step="0.01" className="numeric" value={draft.originalPrice} onChange={event => set('originalPrice', event.target.value)} />
        <FieldErrors messages={fieldErrors.originalPrice} />
      </label>

      <label className="field">
        <span>Offer price (AED){percent !== null && <strong className="mk-saving"> · {percent}% off</strong>}</span>
        <input type="number" min="0" step="0.01" className="numeric" value={draft.promoPrice} onChange={event => set('promoPrice', event.target.value)} />
        <FieldErrors messages={fieldErrors.promoPrice} />
      </label>

      <label className="field">
        <span>Total slots{draft.section === 'Flash' ? '' : ' (optional)'}</span>
        <input type="number" min="1" className="numeric" value={draft.totalSlots} onChange={event => set('totalSlots', event.target.value)} />
        {offer !== null && <small className="mk-hint">{offer.bookedCount} booked so far.</small>}
        <FieldErrors messages={fieldErrors.totalSlots} />
      </label>

      <label className="field">
        <span>Max bookings per day (optional)</span>
        <input type="number" min="1" className="numeric" value={draft.maxBookingsPerDay} onChange={event => set('maxBookingsPerDay', event.target.value)} />
        <FieldErrors messages={fieldErrors.maxBookingsPerDay} />
      </label>

      <fieldset className="field field-wide">
        <legend>Bookable days</legend>
        <div className="mk-chips">
          {WEEKDAYS.map(day => (
            <label key={day} className={draft.eligibleDays.includes(day) ? 'mk-chip mk-chip-on' : 'mk-chip'}>
              <input type="checkbox" checked={draft.eligibleDays.includes(day)} onChange={() => set('eligibleDays', toggle(draft.eligibleDays, day))} />
              {day.slice(0, 3)}
            </label>
          ))}
        </div>
        <FieldErrors messages={fieldErrors.eligibleDays} />
      </fieldset>

      <label className="field">
        <span>From (salon time)</span>
        <input type="time" value={draft.windowStart} onChange={event => set('windowStart', event.target.value)} />
        <FieldErrors messages={fieldErrors.windowStart} />
      </label>

      <label className="field">
        <span>Must finish by</span>
        <input type="time" value={draft.windowEnd} onChange={event => set('windowEnd', event.target.value)} />
        <FieldErrors messages={fieldErrors.windowEnd} />
      </label>

      <label className="field">
        <span>Offer valid from (optional)</span>
        <input type="datetime-local" value={draft.validFrom} onChange={event => set('validFrom', event.target.value)} />
        <small className="mk-hint">Blank: the campaign start.</small>
        <FieldErrors messages={fieldErrors.validFrom} />
      </label>

      <label className="field">
        <span>Offer valid until (optional)</span>
        <input type="datetime-local" value={draft.validUntil} onChange={event => set('validUntil', event.target.value)} />
        <small className="mk-hint">Blank: the campaign end. The countdown runs to this.</small>
        <FieldErrors messages={fieldErrors.validUntil} />
      </label>

      <label className="field">
        <span>Stop taking bookings at (optional)</span>
        <input type="datetime-local" value={draft.bookingClosesAt} onChange={event => set('bookingClosesAt', event.target.value)} />
        <FieldErrors messages={fieldErrors.bookingClosesAt} />
      </label>

      <label className="field">
        <span>Minimum notice (hours)</span>
        <input type="number" min="0" step="0.5" className="numeric" value={draft.minimumNoticeHours} onChange={event => set('minimumNoticeHours', event.target.value)} />
        <FieldErrors messages={fieldErrors.minimumNoticeMinutes} />
      </label>

      <fieldset className="field field-wide">
        <legend>Specific dates only (optional)</legend>
        <div className="mk-inline">
          <input type="date" value={newDate} onChange={event => setNewDate(event.target.value)} aria-label="Add a specific date" />
          <button
            type="button"
            className="button"
            disabled={newDate === '' || draft.dates.includes(newDate)}
            onClick={() => {
              set('dates', [...draft.dates, newDate].sort())
              setNewDate('')
            }}
          >
            Add date
          </button>
        </div>
        {draft.dates.length > 0 && (
          <div className="mk-chips">
            {draft.dates.map(date => (
              <button key={date} type="button" className="mk-chip mk-chip-on" onClick={() => set('dates', draft.dates.filter(item => item !== date))} aria-label={`Remove ${date}`}>
                {date} ×
              </button>
            ))}
          </div>
        )}
        <FieldErrors messages={fieldErrors.dates} />
      </fieldset>

      <fieldset className="field field-wide">
        <legend>Therapists</legend>
        {draft.serviceId === '' && <small className="mk-hint">Choose a service first.</small>}
        {draft.serviceId !== '' && qualified.data === undefined && <small className="mk-hint">Loading therapists…</small>}
        {therapists.length > 0 && (
          <>
            <small className="mk-hint">Leave all unticked to allow every therapist qualified for this service.</small>
            <div className="mk-chips">
              {therapists.map(member => (
                <label key={member.staffId} className={draft.staffIds.includes(member.staffId) ? 'mk-chip mk-chip-on' : 'mk-chip'}>
                  <input type="checkbox" checked={draft.staffIds.includes(member.staffId)} onChange={() => set('staffIds', toggle(draft.staffIds, member.staffId))} />
                  {member.firstName} {member.lastName}
                </label>
              ))}
            </div>
          </>
        )}
        <FieldErrors messages={fieldErrors.staffIds} />
      </fieldset>

      <fieldset className="field field-wide mk-segment">
        <legend>How times are offered</legend>
        <label className="checkbox">
          <input type="radio" name="mode" checked={draft.availabilityMode === 'Automatic'} onChange={() => set('availabilityMode', 'Automatic')} />
          Automatic — any free gap in the calendar inside the days and hours above
        </label>
        <label className="checkbox">
          <input type="radio" name="mode" checked={draft.availabilityMode === 'Manual'} onChange={() => set('availabilityMode', 'Manual')} />
          Manual — only the times I reserve below
        </label>
      </fieldset>

      {draft.availabilityMode === 'Manual' && (
        <fieldset className="field field-wide">
          <legend>Reserved times</legend>
          {draft.reservedSlots.map((slot, index) => (
            <div key={index} className="mk-inline">
              <input
                type="datetime-local"
                aria-label={`Reserved time ${index + 1}`}
                value={slot.startsAt}
                onChange={event => set('reservedSlots', draft.reservedSlots.map((item, i) => (i === index ? { ...item, startsAt: event.target.value } : item)))}
              />
              <select
                aria-label={`Therapist for reserved time ${index + 1}`}
                value={slot.staffId}
                onChange={event => set('reservedSlots', draft.reservedSlots.map((item, i) => (i === index ? { ...item, staffId: event.target.value } : item)))}
              >
                <option value="">Any qualified therapist</option>
                {therapists.map(member => (
                  <option key={member.staffId} value={member.staffId}>{member.firstName} {member.lastName}</option>
                ))}
              </select>
              <button type="button" className="button" onClick={() => set('reservedSlots', draft.reservedSlots.filter((_, i) => i !== index))}>
                Remove
              </button>
            </div>
          ))}
          <div>
            <button type="button" className="button" onClick={() => set('reservedSlots', [...draft.reservedSlots, { startsAt: '', staffId: '' }])}>
              Add reserved time
            </button>
          </div>
          <small className="mk-hint">Each reserved time is still checked against the therapist's real calendar before it is shown.</small>
          <FieldErrors messages={fieldErrors.reservedSlots} />
        </fieldset>
      )}

      <label className="field field-wide">
        <span>Terms &amp; conditions</span>
        <textarea rows={3} maxLength={4000} value={draft.terms} onChange={event => set('terms', event.target.value)} />
        <FieldErrors messages={fieldErrors.terms} />
      </label>

      <label className="field">
        <span>Display order</span>
        <input type="number" min="0" className="numeric" value={draft.displayOrder} onChange={event => set('displayOrder', event.target.value)} />
      </label>

      <label className="checkbox">
        <input type="checkbox" checked={draft.isPaused} onChange={event => set('isPaused', event.target.checked)} />
        Pause this offer (hidden from customers)
      </label>

      <div className="form-actions field-wide">
        <button type="submit" className="button button-primary" disabled={isSaving}>
          {isSaving ? 'Saving…' : offer === null ? 'Add offer' : 'Save offer'}
        </button>
        <button type="button" className="button" onClick={onCancel} disabled={isSaving}>
          Cancel
        </button>
        {onRemove !== undefined && (
          <button type="button" className="button mk-danger" onClick={onRemove} disabled={isSaving}>
            Remove offer
          </button>
        )}
      </div>
    </form>
  )
}
