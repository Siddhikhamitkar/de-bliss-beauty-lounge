import { useState } from 'react'
import { searchIndividualServices } from '../api/catalogue.ts'
import { describeFailure } from '../api/client.ts'
import { getCampaign, OFFER_STATE_LABELS, previewCampaign, removeOffer, runCampaignAction } from '../api/marketing.ts'
import type { Campaign, CampaignAction, CampaignOffer, OfferSection } from '../api/marketing.ts'
import { ConfirmationDialog } from '../components/ConfirmationDialog.tsx'
import { DetailDrawer, DrawerHeader } from '../components/DetailDrawer.tsx'
import { EmptyState } from '../components/EmptyState.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDateTime, formatPrice } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { CampaignForm } from './CampaignForm.tsx'
import { CampaignPreview } from './CampaignPreview.tsx'
import { CampaignReport } from './CampaignReport.tsx'
import { OfferForm } from './OfferForm.tsx'

interface CampaignWorkspaceProps {
  campaignId: string
  onBack: () => void
  /** Starts a push notification draft announcing this campaign. Nothing is sent from here. */
  onAnnounce?: (campaign: Campaign) => void
}

const ACTION_LABELS: Record<CampaignAction, string> = {
  publish: 'Publish',
  pause: 'Pause',
  resume: 'Resume',
  unpublish: 'Move back to draft',
  archive: 'Archive',
}

/** One campaign: its details, its status controls, its flash and monthly offers, preview and figures. */
export function CampaignWorkspace({ campaignId, onBack, onAnnounce }: CampaignWorkspaceProps) {
  const loaded = useAsync(() => getCampaign(campaignId), [campaignId])
  const services = useAsync(() => searchIndividualServices({ status: 'Active', pageSize: 200 }), [])
  const [override, setOverride] = useState<Campaign>()
  const [editingDetails, setEditingDetails] = useState(false)
  const [offerDrawer, setOfferDrawer] = useState<{ offer: CampaignOffer | null; section: OfferSection } | null>(null)
  const [previewOpen, setPreviewOpen] = useState(false)
  const [confirm, setConfirm] = useState<{ kind: 'archive' } | { kind: 'remove'; offer: CampaignOffer } | null>(null)
  const [actionFailure, setActionFailure] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [tab, setTab] = useState<'offers' | 'figures'>('offers')
  const [openedAt] = useState(() => Date.now())

  const campaign = override !== undefined && override.id === campaignId ? override : loaded.data

  const preview = useAsync(
    () => (previewOpen ? previewCampaign(campaignId) : Promise.resolve(null)),
    [previewOpen, campaignId, campaign?.updatedAt, campaign?.offers.length],
  )

  if (loaded.failure !== undefined) {
    return (
      <section className="panel" aria-label="Campaign">
        <ErrorState message={loaded.failure} onRetry={loaded.reload} />
        <div><button type="button" className="button" onClick={onBack}>Back to campaigns</button></div>
      </section>
    )
  }

  if (campaign === undefined) {
    return <section className="panel" aria-label="Campaign"><LoadingState label="Loading campaign…" /></section>
  }

  const run = async (action: CampaignAction) => {
    setActionFailure(undefined)
    setBusy(true)
    try {
      setOverride(await runCampaignAction(campaign.id, action))
      setConfirm(null)
    } catch (error) {
      setActionFailure(describeFailure(error))
      setConfirm(null)
    } finally {
      setBusy(false)
    }
  }

  const remove = async (offer: CampaignOffer) => {
    setActionFailure(undefined)
    setBusy(true)
    try {
      setOverride(await removeOffer(campaign.id, offer.id))
      setOfferDrawer(null)
    } catch (error) {
      setActionFailure(describeFailure(error))
    } finally {
      setBusy(false)
      setConfirm(null)
    }
  }

  const actions: CampaignAction[] =
    campaign.publishState === 'Draft' ? ['publish', 'archive']
      : campaign.publishState === 'Published' ? ['pause', 'unpublish', 'archive']
        : campaign.publishState === 'Paused' ? ['resume', 'unpublish', 'archive']
          : []
  const isArchived = campaign.publishState === 'Archived'
  const startsLater = new Date(campaign.startsAt).getTime() > openedAt

  const section = (name: OfferSection) => campaign.offers.filter(offer => offer.section === name)

  return (
    <section className="panel" aria-label="Campaign">
      <div className="panel-header">
        <div className="panel-heading">
          <button type="button" className="mk-back" onClick={onBack}>← All campaigns</button>
          <h2>
            {campaign.name} <span className={`pill mk-status-${campaign.status}`}>{campaign.status}</span>
          </h2>
          <p className="panel-lede">
            {campaign.type === 'Seasonal' ? 'Custom / seasonal' : campaign.type} · {formatDateTime(campaign.startsAt)} – {formatDateTime(campaign.endsAt)} · {campaign.theme} theme
          </p>
        </div>
        <div className="panel-actions">
          <button type="button" className="button" onClick={() => setPreviewOpen(true)}>Preview</button>
          {onAnnounce !== undefined && campaign.publishState === 'Published' && (
            <button type="button" className="button" onClick={() => onAnnounce(campaign)}>Announce with push</button>
          )}
          {!isArchived && (
            <button type="button" className="button" onClick={() => setEditingDetails(value => !value)}>
              {editingDetails ? 'Close details' : 'Edit details'}
            </button>
          )}
          {actions.map(action => (
            <button
              key={action}
              type="button"
              className={action === 'publish' || action === 'resume' ? 'button button-primary' : 'button'}
              disabled={busy}
              onClick={() => (action === 'archive' ? setConfirm({ kind: 'archive' }) : void run(action))}
            >
              {action === 'publish' && startsLater ? 'Schedule' : ACTION_LABELS[action]}
            </button>
          ))}
        </div>
      </div>

      {actionFailure !== undefined && <p className="banner" role="alert">{actionFailure}</p>}

      {campaign.status === 'Draft' && (
        <p className="mk-note">Draft — customers cannot see it. Add offers, preview, then publish. A future start date schedules it to go live by itself.</p>
      )}

      {editingDetails && (
        <div className="mk-card">
          <CampaignForm
            initial={campaign}
            onSaved={saved => {
              setOverride(saved)
              setEditingDetails(false)
            }}
            onCancel={() => setEditingDetails(false)}
          />
        </div>
      )}

      <div className="mk-tabs" role="tablist">
        <button type="button" role="tab" aria-selected={tab === 'offers'} className={tab === 'offers' ? 'mk-tab mk-tab-on' : 'mk-tab'} onClick={() => setTab('offers')}>Offers</button>
        <button type="button" role="tab" aria-selected={tab === 'figures'} className={tab === 'figures' ? 'mk-tab mk-tab-on' : 'mk-tab'} onClick={() => setTab('figures')}>Figures</button>
      </div>

      {tab === 'figures' && <CampaignReport campaignId={campaign.id} />}

      {tab === 'offers' && (['Flash', 'Monthly'] as const).map(name => (
        <div key={name} className="mk-section">
          <div className="mk-section-head">
            <h3>{name === 'Flash' ? 'Flash / limited-time offers' : 'Monthly offers'}</h3>
            {!isArchived && (
              <button type="button" className="button" disabled={services.data === undefined} onClick={() => setOfferDrawer({ offer: null, section: name })}>
                Add {name === 'Flash' ? 'flash' : 'monthly'} offer
              </button>
            )}
          </div>
          {name === 'Flash' && !campaign.showFlashSection && <p className="mk-note">This section is hidden on the customer page.</p>}
          {name === 'Monthly' && !campaign.showMonthlySection && <p className="mk-note">This section is hidden on the customer page.</p>}

          {section(name).length === 0 ? (
            <EmptyState>No {name.toLowerCase()} offers.</EmptyState>
          ) : (
            <table className="grid">
              <thead>
                <tr>
                  <th scope="col">Offer</th>
                  <th scope="col">Service</th>
                  <th scope="col" className="numeric">Price</th>
                  <th scope="col">When</th>
                  <th scope="col" className="numeric">Slots</th>
                  <th scope="col">Status</th>
                </tr>
              </thead>
              <tbody>
                {section(name).map(offer => (
                  <tr key={offer.id} className="row-clickable" onClick={() => !isArchived && setOfferDrawer({ offer, section: offer.section })}>
                    <th scope="row">{offer.title}</th>
                    <td>{offer.serviceName}</td>
                    <td className="numeric">
                      {offer.originalPrice !== null && <s className="mk-was">{formatPrice(offer.originalPrice)}</s>} {formatPrice(offer.promoPrice)}
                    </td>
                    <td>
                      {offer.eligibleDays.length === 7 ? 'Every day' : offer.eligibleDays.map(day => day.slice(0, 3)).join(', ')}
                      {offer.windowStart !== null && ` · ${offer.windowStart}–${offer.windowEnd ?? 'close'}`}
                      {offer.availabilityMode === 'Manual' && ` · ${offer.reservedSlots.length} reserved`}
                    </td>
                    <td className="numeric">{offer.totalSlots === null ? `${offer.bookedCount} booked` : `${offer.bookedCount} / ${offer.totalSlots}`}</td>
                    <td><span className={`pill mk-state-${offer.state}`}>{offer.isPaused ? 'Paused' : OFFER_STATE_LABELS[offer.state]}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      ))}

      {offerDrawer !== null && services.data !== undefined && (
        <DetailDrawer label="Offer" onClose={() => setOfferDrawer(null)} panelClassName="mk-drawer">
          <DrawerHeader title={offerDrawer.offer === null ? `New ${offerDrawer.section.toLowerCase()} offer` : offerDrawer.offer.title} />
          <OfferFormHost
            campaign={campaign}
            drawer={offerDrawer}
            services={services.data.items}
            onSaved={saved => {
              setOverride(saved)
              setOfferDrawer(null)
            }}
            onRemove={offer => setConfirm({ kind: 'remove', offer })}
            onCancel={() => setOfferDrawer(null)}
          />
        </DetailDrawer>
      )}

      {previewOpen && (
        <DetailDrawer label="Customer preview" onClose={() => setPreviewOpen(false)} panelClassName="mk-drawer mk-drawer-wide">
          <DrawerHeader title="Customer preview" subtitle="What the website and app will show, with live slot counts." />
          {preview.failure !== undefined && <ErrorState message={preview.failure} onRetry={preview.reload} />}
          {preview.data === undefined || preview.data === null ? (
            preview.failure === undefined && <LoadingState label="Building preview…" />
          ) : (
            <CampaignPreview preview={preview.data} />
          )}
        </DetailDrawer>
      )}

      {confirm?.kind === 'archive' && (
        <ConfirmationDialog title="Archive this campaign?" confirmLabel="Archive" busy={busy} onConfirm={() => void run('archive')} onCancel={() => setConfirm(null)}>
          <p>It disappears from customers and can no longer be edited. Bookings already made stay exactly as they are.</p>
        </ConfirmationDialog>
      )}

      {confirm?.kind === 'remove' && (
        <ConfirmationDialog title="Remove this offer?" confirmLabel="Remove offer" busy={busy} onConfirm={() => void remove(confirm.offer)} onCancel={() => setConfirm(null)}>
          <p>“{confirm.offer.title}” will be deleted. An offer that already has bookings cannot be removed — pause it instead.</p>
        </ConfirmationDialog>
      )}
    </section>
  )
}


function OfferFormHost({
  campaign,
  drawer,
  services,
  onSaved,
  onRemove,
  onCancel,
}: {
  campaign: Campaign
  drawer: { offer: CampaignOffer | null; section: OfferSection }
  services: Parameters<typeof OfferForm>[0]['services']
  onSaved: (campaign: Campaign) => void
  onRemove: (offer: CampaignOffer) => void
  onCancel: () => void
}) {
  const offer = drawer.offer

  return (
    <div className="mk-drawer-body">
      <OfferForm
        key={offer?.id ?? `new-${drawer.section}`}
        campaignId={campaign.id}
        offer={offer}
        section={drawer.section}
        services={services}
        onSaved={onSaved}
        onRemove={offer === null || offer.bookedCount > 0 ? undefined : () => onRemove(offer)}
        onCancel={onCancel}
      />
    </div>
  )
}
