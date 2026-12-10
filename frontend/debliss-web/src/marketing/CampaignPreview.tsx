import { OFFER_STATE_LABELS } from '../api/marketing.ts'
import type { CampaignPreview as Preview, PublicOffer } from '../api/marketing.ts'
import { formatDateTime, formatDuration, formatPrice } from '../format.ts'

/**
 * The campaign as customers will see it: the same data the website and the
 * app receive, laid out in the chosen theme's template (flash above monthly).
 * A faithful sketch of the customer pages, not a pixel copy of them.
 */
export function CampaignPreview({ preview }: { preview: Preview }) {
  const nothing = preview.flashOffers.length === 0 && preview.monthlyOffers.length === 0

  return (
    <div className={`mk-preview mk-theme-${preview.theme.toLowerCase()}`}>
      <header
        className="mk-preview-hero"
        style={preview.bannerImageUrl === null ? undefined : { backgroundImage: `linear-gradient(rgb(0 0 0 / 0.35), rgb(0 0 0 / 0.55)), url("${preview.bannerImageUrl}")` }}
      >
        <p className="mk-preview-eyebrow">De Bliss offers</p>
        <h4>{preview.name}</h4>
        {preview.description !== null && <p>{preview.description}</p>}
        <p className="mk-preview-dates">Until {formatDateTime(preview.endsAt)}</p>
      </header>

      {preview.status !== 'Active' && (
        <p className="mk-preview-note">Status: {preview.status}. Customers will only see this while it is Active.</p>
      )}

      {nothing && <p className="mk-preview-note">No offers to show yet.</p>}

      {preview.showFlashSection && preview.flashOffers.length > 0 && (
        <section>
          <h5 className="mk-preview-section">Limited-time offers</h5>
          <div className="mk-preview-grid">
            {preview.flashOffers.map(offer => <PreviewCard key={offer.id} offer={offer} flash />)}
          </div>
        </section>
      )}

      {preview.showMonthlySection && preview.monthlyOffers.length > 0 && (
        <section>
          <h5 className="mk-preview-section">This month's offers</h5>
          <div className="mk-preview-grid">
            {preview.monthlyOffers.map(offer => <PreviewCard key={offer.id} offer={offer} flash={false} />)}
          </div>
        </section>
      )}
    </div>
  )
}

function PreviewCard({ offer, flash }: { offer: PublicOffer; flash: boolean }) {
  return (
    <article className="mk-preview-card">
      <div className="mk-preview-image" style={offer.imageUrl === null ? undefined : { backgroundImage: `url("${offer.imageUrl}")` }}>
        {offer.discountPercent !== null && <span className="mk-preview-badge">-{offer.discountPercent}%</span>}
        {offer.state !== 'Available' && <span className="mk-preview-state">{OFFER_STATE_LABELS[offer.state]}</span>}
      </div>
      <div className="mk-preview-body">
        <strong>{offer.title}</strong>
        <small>{offer.serviceName} · {formatDuration(offer.durationMinutes)}</small>
        <p className="mk-preview-price">
          {offer.originalPrice !== null && <s>AED {formatPrice(offer.originalPrice)}</s>} <b>AED {formatPrice(offer.promoPrice)}</b>
        </p>
        {flash && (
          <small>
            Ends {formatDateTime(offer.validUntil)}
            {offer.remainingSlots !== null && ` · ${offer.remainingSlots} of ${offer.totalSlots} left`}
          </small>
        )}
        {(offer.windowStart !== null || offer.eligibleDays.length < 7) && (
          <small>
            {offer.eligibleDays.length < 7 ? offer.eligibleDays.map(day => day.slice(0, 3)).join(', ') : 'Every day'}
            {offer.windowStart !== null && ` · from ${offer.windowStart}`}
            {offer.windowEnd !== null && ` to ${offer.windowEnd}`}
          </small>
        )}
        <button type="button" className="button button-primary" disabled>
          {offer.isBookable ? 'Book now' : OFFER_STATE_LABELS[offer.state]}
        </button>
      </div>
    </article>
  )
}
