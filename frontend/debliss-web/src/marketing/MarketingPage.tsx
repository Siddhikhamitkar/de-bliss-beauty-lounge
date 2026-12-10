import { useState } from 'react'
import { listCampaigns } from '../api/marketing.ts'
import { EmptyState } from '../components/EmptyState.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDateTime } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { CampaignForm } from './CampaignForm.tsx'
import { CampaignReport } from './CampaignReport.tsx'
import { CampaignWorkspace } from './CampaignWorkspace.tsx'

/**
 * Marketing & campaign management. One campaign is live at a time; each
 * holds flash offers (countdown, slots) shown above monthly offers. Status
 * follows the dates on its own once a campaign is published.
 */
export function MarketingPage() {
  const [view, setView] = useState<{ kind: 'list' } | { kind: 'new' } | { kind: 'campaign'; id: string }>({ kind: 'list' })
  const [tab, setTab] = useState<'campaigns' | 'report'>('campaigns')
  const campaigns = useAsync(() => (view.kind === 'list' ? listCampaigns() : Promise.resolve(undefined)), [view.kind])

  if (view.kind === 'campaign') {
    return <CampaignWorkspace campaignId={view.id} onBack={() => setView({ kind: 'list' })} />
  }

  if (view.kind === 'new') {
    return (
      <section className="panel" aria-label="New campaign">
        <div className="panel-header"><h2>New campaign</h2></div>
        <CampaignForm initial={null} onSaved={created => setView({ kind: 'campaign', id: created.id })} onCancel={() => setView({ kind: 'list' })} />
      </section>
    )
  }

  return (
    <section className="panel" aria-label="Marketing and campaigns">
      <div className="panel-header">
        <div className="panel-heading">
          <h2>Marketing &amp; Campaigns</h2>
          <p className="panel-lede">The offers page on the website and in the app. Changes appear for customers straight away — no app update needed.</p>
        </div>
        <button type="button" className="button button-primary" onClick={() => setView({ kind: 'new' })}>
          New campaign
        </button>
      </div>

      <div className="mk-tabs" role="tablist">
        <button type="button" role="tab" aria-selected={tab === 'campaigns'} className={tab === 'campaigns' ? 'mk-tab mk-tab-on' : 'mk-tab'} onClick={() => setTab('campaigns')}>Campaigns</button>
        <button type="button" role="tab" aria-selected={tab === 'report'} className={tab === 'report' ? 'mk-tab mk-tab-on' : 'mk-tab'} onClick={() => setTab('report')}>Offer report</button>
      </div>

      {tab === 'report' && <CampaignReport />}

      {tab === 'campaigns' && (
        <>
          {campaigns.failure !== undefined && <ErrorState message={campaigns.failure} onRetry={campaigns.reload} />}
          {campaigns.data === undefined && campaigns.failure === undefined && <LoadingState label="Loading campaigns…" />}
          {campaigns.data !== undefined && campaigns.data.length === 0 && (
            <EmptyState>No campaigns yet. Create one, add its offers, preview it, then publish.</EmptyState>
          )}
          {campaigns.data !== undefined && campaigns.data.length > 0 && (
            <table className="grid">
              <thead>
                <tr>
                  <th scope="col">Campaign</th>
                  <th scope="col">Type</th>
                  <th scope="col">Status</th>
                  <th scope="col">Runs</th>
                  <th scope="col" className="numeric">Flash</th>
                  <th scope="col" className="numeric">Monthly</th>
                  <th scope="col" className="numeric">Bookings</th>
                </tr>
              </thead>
              <tbody>
                {campaigns.data.map(campaign => (
                  <tr key={campaign.id} className="row-clickable" onClick={() => setView({ kind: 'campaign', id: campaign.id })}>
                    <th scope="row">
                      <button type="button" className="mk-link" onClick={() => setView({ kind: 'campaign', id: campaign.id })}>{campaign.name}</button>
                    </th>
                    <td>{campaign.type === 'Seasonal' ? 'Custom / seasonal' : campaign.type}</td>
                    <td><span className={`pill mk-status-${campaign.status}`}>{campaign.status}</span></td>
                    <td>{formatDateTime(campaign.startsAt)} – {formatDateTime(campaign.endsAt)}</td>
                    <td className="numeric">{campaign.flashOfferCount}</td>
                    <td className="numeric">{campaign.monthlyOfferCount}</td>
                    <td className="numeric">{campaign.bookedCount}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </>
      )}
    </section>
  )
}
