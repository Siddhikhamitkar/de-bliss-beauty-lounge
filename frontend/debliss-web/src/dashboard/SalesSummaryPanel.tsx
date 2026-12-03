import { useState } from 'react'
import { getSalesSummary } from '../api/sales.ts'
import type { SalesSummary, UnpaidBill } from '../api/sales.ts'
import { ErrorState } from '../components/ErrorState.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDate, formatMoney } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { ExpensesCard } from './ExpensesCard.tsx'
import { isoDay, lastSevenDays } from './salesDays.ts'

interface SalesSummaryPanelProps {
  /** Bumped after a checkout elsewhere so the figures reload. */
  revision?: number
  /** The owner may open any day; reception gets the last seven only. */
  isOwner: boolean
  /** A completed visit with no bill yet: open the checkout for it. */
  onCheckout: (appointmentId: string) => void
  /** An open bill: resume its checkout. */
  onOpenInvoice: (invoiceId: string) => void
}

const UNPAID_LABELS: Record<string, string> = {
  NotBilled: 'Not checked out',
  Draft: 'Bill started',
  Issued: 'Bill issued',
  PartiallyPaid: 'Part paid',
}

/**
 * The front desk's day in money: what came in by method, the tips on top,
 * who still owes, and the cash paid out. The drawer figure at the end is
 * what the cash count should match.
 */
export function SalesSummaryPanel({ revision = 0, isOwner, onCheckout, onOpenInvoice }: SalesSummaryPanelProps) {
  // Read once on open: the chips and the date limit follow the day the panel was opened.
  const [now] = useState(() => new Date())
  const [day, setDay] = useState(() => isoDay(now))
  const [localRevision, setLocalRevision] = useState(0)
  const summary = useAsync(() => getSalesSummary(day), [day, revision, localRevision])
  const days = lastSevenDays(now)
  const data = summary.data

  return (
    <section className="sales" aria-label="Sales summary">
      <header className="sales-head">
        <div>
          <h2>{data === undefined || data.isToday ? 'Sales today' : `Sales · ${formatDate(data.date)}`}</h2>
          <p className="sales-sub">
            {data === undefined
              ? 'Cash, card, tips and expenses for the day.'
              : `${formatMoney('AED', data.collected)} collected from ${data.paidInvoiceCount} paid ${data.paidInvoiceCount === 1 ? 'bill' : 'bills'}`}
          </p>
        </div>
        <div className="sales-days" role="group" aria-label="Choose a day">
          {days.map(option => (
            <button
              key={option.iso}
              type="button"
              className={option.iso === day ? 'sales-day is-active' : 'sales-day'}
              aria-pressed={option.iso === day}
              onClick={() => setDay(option.iso)}
            >
              {option.label}
            </button>
          ))}
          {isOwner && (
            <input
              type="date"
              className="sales-day-picker"
              aria-label="Pick any day"
              value={day}
              max={isoDay(now)}
              onChange={event => {
                if (event.target.value !== '') {
                  setDay(event.target.value)
                }
              }}
            />
          )}
        </div>
      </header>

      {summary.failure !== undefined && <ErrorState message={summary.failure} onRetry={summary.reload} />}
      {data === undefined && summary.failure === undefined && <LoadingState label="Loading sales…" />}

      {data !== undefined && (
        <>
          <SalesTiles data={data} />
          <div className="sales-split">
            <UnpaidBlock data={data} onCheckout={onCheckout} onOpenInvoice={onOpenInvoice} />
            <ExpensesCard
              expenses={data.expenses}
              total={data.expensesTotal}
              canAdd={data.isToday}
              onChanged={() => setLocalRevision(value => value + 1)}
            />
          </div>
        </>
      )}
    </section>
  )
}

function SalesTiles({ data }: { data: SalesSummary }) {
  const tiles: { key: string; label: string; value: string; tone: string; hint?: string }[] = [
    { key: 'cash', label: 'Cash', value: formatMoney('AED', data.cash), tone: 'cash' },
    { key: 'card', label: 'Card', value: formatMoney('AED', data.card), tone: 'card' },
    { key: 'bank', label: 'Bank transfer', value: formatMoney('AED', data.bankTransfer), tone: 'bank' },
    ...(data.other !== 0
      ? [{ key: 'other', label: 'Other', value: formatMoney('AED', data.other), tone: 'bank' }]
      : []),
    { key: 'tips', label: 'Tips', value: formatMoney('AED', data.tips), tone: 'tips', hint: 'included above' },
    { key: 'expenses', label: 'Expenses', value: `−${formatMoney('AED', data.expensesTotal)}`, tone: 'expenses' },
  ]

  return (
    <div className="sales-tiles">
      {tiles.map(tile => (
        <div key={tile.key} className={`sales-tile sales-tile--${tile.tone}`}>
          <span className="sales-tile-label">{tile.label}</span>
          <span className="sales-tile-value">{tile.value}</span>
          {tile.hint !== undefined && <span className="sales-tile-hint">{tile.hint}</span>}
        </div>
      ))}
      <div className="sales-tile sales-tile--drawer">
        <span className="sales-tile-label">Cash in drawer</span>
        <span className="sales-tile-value">{formatMoney('AED', data.cashInDrawer)}</span>
        <span className="sales-tile-hint">cash − expenses</span>
      </div>
    </div>
  )
}

function UnpaidBlock({
  data,
  onCheckout,
  onOpenInvoice,
}: {
  data: SalesSummary
  onCheckout: (appointmentId: string) => void
  onOpenInvoice: (invoiceId: string) => void
}) {
  return (
    <div className="sales-block" aria-label="Unpaid" role="group">
      <div className="sales-block-head">
        <h3>Unpaid</h3>
        <span className={data.unpaidTotal > 0 ? 'sales-block-total is-owed' : 'sales-block-total'}>
          {formatMoney('AED', data.unpaidTotal)}
        </span>
      </div>
      {data.unpaid.length === 0 ? (
        <p className="sales-empty">Everyone has paid.</p>
      ) : (
        <ul className="sales-list">
          {data.unpaid.map(bill => (
            <UnpaidRow
              key={bill.invoiceId ?? bill.appointmentId ?? bill.clientName}
              bill={bill}
              onCheckout={onCheckout}
              onOpenInvoice={onOpenInvoice}
            />
          ))}
        </ul>
      )}
    </div>
  )
}

function UnpaidRow({
  bill,
  onCheckout,
  onOpenInvoice,
}: {
  bill: UnpaidBill
  onCheckout: (appointmentId: string) => void
  onOpenInvoice: (invoiceId: string) => void
}) {
  const open =
    bill.invoiceId !== null
      ? () => onOpenInvoice(bill.invoiceId!)
      : bill.appointmentId !== null
        ? () => onCheckout(bill.appointmentId!)
        : undefined

  return (
    <li className="sales-list-row">
      <span className="sales-list-main">
        <span className="sales-list-title">{bill.clientName}</span>
        <span className="sales-list-sub">
          {UNPAID_LABELS[bill.kind] ?? bill.kind}
          {bill.description !== '' && ` · ${bill.description}`}
        </span>
      </span>
      <span className="sales-list-amount">{formatMoney('AED', bill.amountDue)}</span>
      {open !== undefined && (
        <button type="button" className="button button-compact" onClick={open}>
          Checkout
        </button>
      )}
    </li>
  )
}
