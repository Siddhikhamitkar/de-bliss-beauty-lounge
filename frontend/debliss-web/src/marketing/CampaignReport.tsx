import { getCampaignReport, OFFER_STATE_LABELS } from '../api/marketing.ts'
import { EmptyState } from '../components/EmptyState.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatPrice } from '../format.ts'
import { useAsync } from '../useAsync.ts'

/** Practical offer reporting: bookings, remaining slots and revenue at the agreed offer price, most booked first. */
export function CampaignReport({ campaignId }: { campaignId?: string }) {
  const report = useAsync(() => getCampaignReport(campaignId), [campaignId])

  if (report.failure !== undefined) {
    return <ErrorState message={report.failure} onRetry={report.reload} />
  }

  if (report.data === undefined) {
    return <LoadingState label="Loading offer report…" />
  }

  const data = report.data

  return (
    <div className="mk-report">
      <div className="mk-kpis">
        <div className="mk-kpi"><span>Offer bookings</span><strong>{data.totalBookings}</strong></div>
        <div className="mk-kpi"><span>Booked revenue</span><strong>AED {formatPrice(data.totalBookedRevenue)}</strong></div>
        <div className="mk-kpi"><span>Completed revenue</span><strong>AED {formatPrice(data.totalCompletedRevenue)}</strong></div>
      </div>

      {data.offers.length === 0 ? (
        <EmptyState>No offers yet.</EmptyState>
      ) : (
        <table className="grid">
          <thead>
            <tr>
              <th scope="col">Offer</th>
              {campaignId === undefined && <th scope="col">Campaign</th>}
              <th scope="col">Section</th>
              <th scope="col">Status</th>
              <th scope="col" className="numeric">Booked</th>
              <th scope="col" className="numeric">Remaining</th>
              <th scope="col" className="numeric">Completed</th>
              <th scope="col" className="numeric">Cancelled</th>
              <th scope="col" className="numeric">Booked revenue</th>
            </tr>
          </thead>
          <tbody>
            {data.offers.map(row => (
              <tr key={row.offerId}>
                <th scope="row">{row.offerTitle}</th>
                {campaignId === undefined && <td>{row.campaignName}</td>}
                <td>{row.section}</td>
                <td><span className={`pill mk-state-${row.state}`}>{OFFER_STATE_LABELS[row.state]}</span></td>
                <td className="numeric">{row.booked}</td>
                <td className="numeric">{row.remaining === null ? '—' : `${row.remaining} / ${row.totalSlots}`}</td>
                <td className="numeric">{row.completed}</td>
                <td className="numeric">{row.cancelled}</td>
                <td className="numeric">{formatPrice(row.bookedRevenue)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  )
}
