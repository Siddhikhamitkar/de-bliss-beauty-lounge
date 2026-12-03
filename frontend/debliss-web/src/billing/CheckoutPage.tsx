import { useEffect, useState } from 'react'
import {
  addInvoiceLine,
  checkoutInvoice,
  getInvoice,
  getReceipt,
  removeInvoiceLine,
  setInvoiceTip,
  startInvoice,
  updateInvoiceLine,
  validateCoupon,
} from '../api/billing.ts'
import { getSellableProducts } from '../api/inventory.ts'
import { getTaxSettings } from '../api/settings.ts'
import { ApiError, describeFailure } from '../api/client.ts'
import {
  DISCOUNT_TYPE_LABELS,
  DISCOUNT_TYPES,
  PAYMENT_METHODS,
  PAYMENT_METHOD_LABELS,
  TIP_PERCENTAGE_OPTIONS,
} from '../api/contracts.ts'
import type {
  CheckoutInvoiceRequest,
  CouponValidation,
  DiscountType,
  InventoryProductOption,
  Invoice,
  InvoiceItem,
  PaymentMethod,
  Receipt,
} from '../api/contracts.ts'
import { EmptyState } from '../components/EmptyState.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { FieldErrors } from '../components/FieldErrors.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatMoney, formatPrice } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { ReceiptOverlay } from './ReceiptOverlay.tsx'
import { useCheckoutPreview } from './useCheckoutPreview.ts'

interface CheckoutPageProps {
  /** The completed appointment being checked out; the invoice loads on mount. */
  appointmentId?: string
  /** An existing draft invoice opened directly, e.g. a walk-in retail sale. */
  invoiceId?: string
  onClose: () => void
  /** A payment landed; the billing list should reload when it is next shown. */
  onPaid: () => void
}

function round2(value: number): number {
  return Math.round(value * 100) / 100
}

function parseNumber(text: string): number | null {
  if (text.trim() === '') {
    return null
  }

  const value = Number(text)

  return Number.isNaN(value) ? null : value
}

/** The first field-level message a line mutation failed with, if any. */
function lineErrorText(error: unknown): string {
  if (error instanceof ApiError) {
    const first = Object.values(error.errors).flat()[0]

    if (first !== undefined) {
      return first
    }
  }

  return describeFailure(error)
}

function productOptionLabel(product: InventoryProductOption): string {
  const identity = product.brand === null ? product.name : `${product.name} · ${product.brand}`

  return `${identity} — ${formatPrice(product.sellingPrice)}`
}

/** Product lines are hand-added and editable; service lines come from the booking. */
function isProductLine(item: InvoiceItem): boolean {
  return item.productId != null
}

/** The reference field's real-world label depends on how the money arrived. */
const REFERENCE_LABELS: Record<PaymentMethod, string> = {
  Cash: 'Reference (optional)',
  Card: 'Receipt reference (optional)',
  BankTransfer: 'Transaction reference (optional)',
}

/**
 * The receptionist's checkout: the appointment's services load automatically
 * (or, for a walk-in retail sale, the bill starts empty and fills with
 * products from the picker), one coupon and one manual discount can come off,
 * a tip rides on top of the VAT-adjusted total, and one of three payment
 * methods closes the visit. The server revalidates every number — including
 * the tax, the tip and the stock behind each product line; this screen only
 * previews it.
 */
export function CheckoutPage({ appointmentId, invoiceId, onClose, onPaid }: CheckoutPageProps) {
  const invoice = useAsync(
    () =>
      appointmentId !== undefined
        ? startInvoice(appointmentId)
        : getInvoice(invoiceId ?? ''),
    [appointmentId, invoiceId],
  )
  const record = invoice.data
  // The active retail catalogue behind the product picker; viewing it is part
  // of both roles, so it loads for every checkout.
  const products = useAsync(() => getSellableProducts(), [])
  // The salon's live VAT configuration — the rate is never hardcoded here, and
  // the server recomputes the payable amount from the same settings, rejecting
  // a collected amount that disagrees with what this preview shows.
  const taxSettings = useAsync(() => getTaxSettings(), [])

  const [couponInput, setCouponInput] = useState('')
  const [coupon, setCoupon] = useState<CouponValidation>()
  const [couponBusy, setCouponBusy] = useState(false)
  const [couponFailure, setCouponFailure] = useState<string>()
  const [discountType, setDiscountType] = useState<DiscountType>('Fixed')
  const [discountValue, setDiscountValue] = useState('')
  const [method, setMethod] = useState<PaymentMethod>('Cash')
  const [amountOverride, setAmountOverride] = useState<string>()
  const [reference, setReference] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [submitFailure, setSubmitFailure] = useState<string>()
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>()
  const [receipt, setReceipt] = useState<Receipt>()
  const [receiptFailure, setReceiptFailure] = useState<string>()
  const [selectedProductId, setSelectedProductId] = useState('')
  const [productQty, setProductQty] = useState('1')
  // Product-line quantities are typed here until blur/Enter commits them.
  const [qtyEdits, setQtyEdits] = useState<Record<string, string>>({})
  const [lineBusy, setLineBusy] = useState(false)
  const [lineFailure, setLineFailure] = useState<string>()
  // The tip choice: one of the fixed percentages, a hand-keyed amount, or none.
  const [tipMode, setTipMode] = useState<'none' | 'percentage' | 'custom'>('none')
  const [tipPercentage, setTipPercentage] = useState<number | null>(null)
  const [tipCustomInput, setTipCustomInput] = useState('')
  const [tipFailure, setTipFailure] = useState<string>()
  const [pointsInput, setPointsInput] = useState('0')
  // useAsync keeps its previous data during reload. Block quotes until the new
  // line snapshot arrives, rather than authorizing the pre-mutation invoice.
  const [refreshingFrom, setRefreshingFrom] = useState<Invoice>()

  // Resuming a checkout whose invoice was already paid shows its receipt.
  const paidInvoiceId = record !== undefined && record.status === 'Paid' ? record.id : undefined

  useEffect(() => {
    if (paidInvoiceId === undefined || receipt !== undefined || receiptFailure !== undefined) {
      return
    }

    let cancelled = false

    getReceipt(paidInvoiceId)
      .then(value => {
        if (!cancelled) {
          setReceipt(value)
        }
      })
      .catch((error: unknown) => {
        if (!cancelled) {
          setReceiptFailure(describeFailure(error))
        }
      })

    return () => {
      cancelled = true
    }
  }, [paidInvoiceId, receipt, receiptFailure])

  // A draft remembers the tip choice saved on it, so an interrupted checkout
  // resumes where it left off. Synced during render — the same pattern useAsync
  // itself uses — and only once per invoice: later reloads (adding a product,
  // for example) keep whatever the receptionist has chosen since.
  const [tipRestoredFor, setTipRestoredFor] = useState<string>()

  if (record !== undefined && tipRestoredFor !== record.id) {
    setTipRestoredFor(record.id)

    if (record.tipPercentage != null) {
      setTipMode('percentage')
      setTipPercentage(record.tipPercentage)
    } else if ((record.tipAmount ?? 0) > 0) {
      setTipMode('custom')
      setTipCustomInput(String(record.tipAmount))
    }
  }

  const hasCustomer = record?.customerId != null
  const currency = record?.currency ?? ''
  const bundleName = record?.bundleName ?? null
  const discountable = round2((record?.subTotal ?? 0) - (record?.bundleDiscount ?? 0))
  const discountNumber = parseNumber(discountValue)
  const tipCustom = tipMode === 'custom' ? parseNumber(tipCustomInput) : null
  const points = parseNumber(pointsInput)
  const invalidPoints = points === null || !Number.isFinite(points) || points < 0
  const uncommittedLines = Object.entries(qtyEdits).some(([id, value]) => {
    const item = record?.items.find(line => line.id === id)
    return item !== undefined && parseNumber(value) !== item.quantity
  })
  const linesPending = lineBusy || (refreshingFrom !== undefined && refreshingFrom === record) || uncommittedLines
  const previewRequest: CheckoutInvoiceRequest = {
    couponCode: coupon?.code ?? null,
    manualDiscountType: discountNumber !== null && discountNumber !== 0 ? discountType : null,
    manualDiscountValue: discountNumber !== null && discountNumber !== 0 ? discountNumber : null,
    paymentMethod: 'Cash', amount: null, reference: null,
    tipPercentage: tipMode === 'percentage' ? tipPercentage : null,
    tipAmount: tipMode === 'custom' ? tipCustom : null,
    loyaltyPointsToRedeem: invalidPoints ? 0 : points,
  }
  const quote = useCheckoutPreview(record, previewRequest,
    JSON.stringify([couponInput, discountType, discountValue, tipMode, tipCustomInput, qtyEdits]),
    linesPending || couponBusy || invoice.failure !== undefined, pointsInput)
  const preview = invalidPoints ? undefined : quote.data
  const loyalty = quote.base?.loyalty
  const quoteBlocked = hasCustomer && preview === undefined
  // Linked customers always use the complete server preview, not locally
  // reconstructed VAT/tip. Walk-ins retain the existing no-loyalty arithmetic.
  const subtotal = preview?.subTotal ?? record?.subTotal ?? 0
  const bundleDiscount = preview?.bundleDiscount ?? record?.bundleDiscount ?? 0
  const couponDiscount = preview?.couponDiscount ?? coupon?.discountAmount ?? 0
  const manualDiscount = preview?.manualDiscount ?? (
    discountNumber !== null && discountNumber > 0
      ? discountType === 'Percentage' ? round2((discountNumber / 100) * discountable) : discountNumber
      : 0)
  const loyaltyDiscount = preview?.loyalty.discount ?? 0
  const total = round2(Math.max(0, subtotal - bundleDiscount - couponDiscount - manualDiscount - loyaltyDiscount))
  const taxRate = preview?.taxRate ?? taxSettings.data?.taxRate ?? 0
  const pricesIncludeTax = preview?.pricesIncludeTax ?? taxSettings.data?.pricesIncludeTax ?? false
  const taxTotal = preview?.taxTotal ?? round2(pricesIncludeTax ? (total * taxRate) / (100 + taxRate) : (total * taxRate) / 100)
  const tipBase = pricesIncludeTax ? total : round2(total + taxTotal)
  const tipTotal = preview?.tipAmount ?? (
    tipMode === 'percentage' && tipPercentage !== null
      ? round2((tipBase * tipPercentage) / 100)
      : tipCustom !== null && tipCustom > 0 ? tipCustom : 0)
  const payable = preview?.totalAmount ?? round2(total + tipTotal + (pricesIncludeTax ? 0 : taxTotal))
  const amount = amountOverride ?? (quoteBlocked ? '' : payable.toFixed(2))

  function applyCoupon() {
    const code = couponInput.trim()

    if (code === '') {
      return
    }

    setCouponBusy(true)
    setCouponFailure(undefined)

    validateCoupon({ code, subtotal: discountable })
      .then(setCoupon)
      .catch((error: unknown) => {
        if (error instanceof ApiError && error.errors['code']?.[0] !== undefined) {
          setCouponFailure(error.errors['code'][0])
        } else {
          setCouponFailure(describeFailure(error))
        }
      })
      .finally(() => setCouponBusy(false))
  }

  /**
   * Persists the tip choice on the draft so an interrupted checkout resumes
   * with it. Fire-and-forget by design: the preview above must react instantly,
   * and checkout re-sends the tip anyway, so a lost save only costs the resume
   * convenience — never the money.
   */
  function saveTipChoice(percentage: number | null, tipAmount: number | null) {
    if (record === undefined) {
      return
    }

    setTipFailure(undefined)

    setInvoiceTip(record.id, { tipPercentage: percentage, tipAmount }).catch(
      (error: unknown) => {
        setTipFailure(describeFailure(error))
      },
    )
  }

  /**
   * The typed tip amount is committed to the draft once the receptionist
   * leaves the field — not on every keystroke.
   */
  function commitCustomTip() {
    if (record === undefined) {
      return
    }

    const value = parseNumber(tipCustomInput)

    saveTipChoice(null, value !== null && value > 0 ? value : null)
  }

  function completePayment() {
    if (record === undefined || quoteBlocked || linesPending || submitting || couponBusy) {
      return
    }

    const parsedAmount = parseNumber(amount)
    const request: CheckoutInvoiceRequest = {
      ...(hasCustomer ? { loyaltyPointsToRedeem: preview!.loyalty.pointsToRedeem } : {}),
      couponCode: coupon?.code ?? null,
      manualDiscountType: manualDiscount > 0 ? discountType : null,
      manualDiscountValue: manualDiscount > 0 ? discountNumber : null,
      paymentMethod: method,
      amount: parsedAmount,
      reference: reference.trim() === '' ? null : reference.trim(),
      tipPercentage: tipMode === 'percentage' ? tipPercentage : null,
      tipAmount: tipMode === 'custom' && tipCustom !== null && tipCustom > 0 ? tipCustom : null,
    }

    setSubmitting(true)
    setSubmitFailure(undefined)
    setFieldErrors(undefined)

    checkoutInvoice(record.id, request)
      .then(value => {
        setReceipt(value)
        onPaid()
      })
      .catch((error: unknown) => {
        if (error instanceof ApiError && Object.keys(error.errors).length > 0) {
          setFieldErrors(error.errors)
        } else {
          setSubmitFailure(describeFailure(error))
        }
        if (hasCustomer && error instanceof ApiError && (error.status === 409 || error.errors['loyaltyPointsToRedeem'] !== undefined)) {
          setPointsInput('0')
          setAmountOverride(undefined)
          quote.reload()
          setSubmitFailure(`${describeFailure(error)} Review the refreshed total and select loyalty points again before collecting payment.`)
        }
      })
      .finally(() => setSubmitting(false))
  }

  function addProduct() {
    if (record === undefined || selectedProductId === '') {
      return
    }

    const quantity = parseNumber(productQty)

    if (quantity === null) {
      return
    }

    setLineBusy(true)
    setLineFailure(undefined)

    addInvoiceLine(record.id, { productId: selectedProductId, quantity })
      .then(() => {
        setSelectedProductId('')
        setProductQty('1')
        setRefreshingFrom(record)
        invoice.reload()
      })
      .catch((error: unknown) => setLineFailure(lineErrorText(error)))
      .finally(() => setLineBusy(false))
  }

  function commitQuantity(item: InvoiceItem) {
    const text = qtyEdits[item.id]

    if (record === undefined || text === undefined) {
      return
    }

    const quantity = parseNumber(text)

    // An untouched or unparseable edit falls back to the server's number.
    if (quantity === null || quantity === item.quantity) {
      setQtyEdits(current => {
        const next = { ...current }
        delete next[item.id]
        return next
      })
      return
    }

    setLineBusy(true)
    setLineFailure(undefined)

    updateInvoiceLine(record.id, item.id, { quantity })
      .then(() => {
        setQtyEdits({})
        setRefreshingFrom(record)
        invoice.reload()
      })
      .catch((error: unknown) => setLineFailure(lineErrorText(error)))
      .finally(() => setLineBusy(false))
  }

  function removeLine(item: InvoiceItem) {
    if (record === undefined) {
      return
    }

    setLineBusy(true)
    setLineFailure(undefined)

    removeInvoiceLine(record.id, item.id)
      .then(() => {
        setQtyEdits({})
        setRefreshingFrom(record)
        invoice.reload()
      })
      .catch((error: unknown) => setLineFailure(lineErrorText(error)))
      .finally(() => setLineBusy(false))
  }

  const hasProductLines = record?.items.some(isProductLine) ?? false

  const customerLabel = record?.customerName ?? record?.walkInCustomerName ?? 'Walk-in customer'

  return (
    <div className="checkout-overlay" role="dialog" aria-modal="true" aria-label="Checkout">
      <div className="checkout-panel">
        <header className="checkout-head">
          <div>
            <h2>Checkout</h2>
            {record !== undefined && (
              <p className="checkout-customer">
                {record.invoiceNumber} · {customerLabel}
              </p>
            )}
          </div>
          <button type="button" className="checkout-close" aria-label="Close checkout" onClick={onClose}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" /></svg>
          </button>
        </header>

        {invoice.failure !== undefined && (
          <ErrorState message={invoice.failure} onRetry={invoice.reload} />
        )}

        {record === undefined && invoice.failure === undefined && (
          <LoadingState label="Loading checkout…" />
        )}

        {receiptFailure !== undefined && (
          <p className="banner" role="alert">{receiptFailure}</p>
        )}

        {!hasCustomer && taxSettings.failure !== undefined && (
          <p className="banner" role="alert">
            Could not load the VAT settings — the preview below may not match what the server
            charges: {taxSettings.failure}
          </p>
        )}

        {record !== undefined && record.status === 'Draft' && (
          <section className="checkout-layout" aria-label="Checkout details">
            <div className="checkout-main">
              <div className="checkout-card">
                <h3 className="checkout-card-title">Items</h3>
                {record.items.length === 0 ? (
                  <EmptyState>No items yet — add a retail product below.</EmptyState>
                ) : (
                  <div className="checkout-items-scroll">
                  <table className="grid checkout-items">
                    <thead>
                      <tr>
                        <th scope="col">Item</th>
                        <th scope="col" className="numeric">Qty</th>
                        <th scope="col" className="numeric">Price</th>
                        <th scope="col" className="numeric">Amount</th>
                        {hasProductLines && <th scope="col">Actions</th>}
                      </tr>
                    </thead>
                    <tbody>
                      {record.items.map(item => (
                        <tr key={item.id}>
                          <td>{item.description}</td>
                          {isProductLine(item) ? (
                            <td className="numeric">
                              <input
                                type="number"
                                className="checkout-qty-input"
                                aria-label={`Quantity of ${item.description}`}
                                min="0.01"
                                step="0.01"
                                value={qtyEdits[item.id] ?? String(item.quantity)}
                                disabled={lineBusy}
                                onChange={event =>
                                  setQtyEdits(current => ({
                                    ...current,
                                    [item.id]: event.target.value,
                                  }))
                                }
                                onBlur={() => commitQuantity(item)}
                                onKeyDown={event => {
                                  if (event.key === 'Enter') {
                                    commitQuantity(item)
                                  }
                                }}
                              />
                            </td>
                          ) : (
                            <td className="numeric">{item.quantity}</td>
                          )}
                          <td className="numeric">{formatPrice(item.unitPrice)}</td>
                          <td className="numeric">{formatPrice(item.lineTotal)}</td>
                          {hasProductLines && (
                            <td>
                              {isProductLine(item) && (
                                <button
                                  type="button"
                                  className="button"
                                  disabled={lineBusy}
                                  onClick={() => removeLine(item)}
                                >
                                  Remove
                                </button>
                              )}
                            </td>
                          )}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                  </div>
                )}

                <div className="field">
                  <span>Add retail product</span>
                  <div className="checkout-product-row">
                    <select
                      name="product"
                      aria-label="Retail product"
                      value={selectedProductId}
                      disabled={lineBusy}
                      onChange={event => setSelectedProductId(event.target.value)}
                    >
                      <option value="">Select a product…</option>
                      {(products.data ?? []).map(product => (
                        <option
                          key={product.id}
                          value={product.id}
                          disabled={product.currentStock <= 0}
                        >
                          {productOptionLabel(product)}
                          {product.currentStock <= 0 ? ' — out of stock' : ''}
                        </option>
                      ))}
                    </select>
                    <input
                      type="number"
                      name="productQuantity"
                      aria-label="Product quantity"
                      min="0.01"
                      step="0.01"
                      value={productQty}
                      disabled={lineBusy}
                      onChange={event => setProductQty(event.target.value)}
                    />
                    <button
                      type="button"
                      className="button"
                      disabled={
                        lineBusy || selectedProductId === '' || parseNumber(productQty) === null
                      }
                      onClick={addProduct}
                    >
                      Add
                    </button>
                  </div>
                  {products.data !== undefined && products.data.length === 0 && (
                    <p className="row-subtext">No active retail products in the catalogue.</p>
                  )}
                  {products.failure !== undefined && (
                    <p className="banner" role="alert">{products.failure}</p>
                  )}
                  {lineFailure !== undefined && (
                    <p className="banner" role="alert">{lineFailure}</p>
                  )}
                </div>
              </div>

              <div className="checkout-card">
                <h3 className="checkout-card-title">Discounts and tip</h3>
                <div className="checkout-adjustments">
                  <div className="field">
                    <span>Coupon code</span>
                    {coupon === undefined ? (
                      <>
                        <div className="checkout-coupon-row">
                          <input
                            type="text"
                            name="couponCode"
                            placeholder="e.g. BLISS20"
                            value={couponInput}
                            disabled={couponBusy}
                            onChange={event => setCouponInput(event.target.value)}
                          />
                          <button
                            type="button"
                            className="button"
                            disabled={couponBusy}
                            onClick={applyCoupon}
                          >
                            Apply
                          </button>
                        </div>
                        {couponFailure !== undefined && (
                          <p className="banner" role="alert">{couponFailure}</p>
                        )}
                      </>
                    ) : (
                      <div className="checkout-applied-coupon">
                        <strong>{coupon.code}</strong>
                        <span>applied</span>
                        <button
                          type="button"
                          className="button"
                          onClick={() => {
                            setCoupon(undefined)
                            setCouponInput('')
                            setCouponFailure(undefined)
                          }}
                        >
                          Remove
                        </button>
                      </div>
                    )}
                    <FieldErrors messages={fieldErrors?.['couponCode']} />
                  </div>

                  <div className="field">
                    <span>Manual discount</span>
                    <div className="checkout-split-row">
                      <select
                        name="manualDiscountType"
                        aria-label="Discount type"
                        value={discountType}
                        onChange={event => setDiscountType(event.target.value as DiscountType)}
                      >
                        {DISCOUNT_TYPES.map(type => (
                          <option key={type} value={type}>
                            {DISCOUNT_TYPE_LABELS[type]}
                          </option>
                        ))}
                      </select>
                      <input
                        type="number"
                        name="manualDiscountValue"
                        aria-label="Discount value"
                        min="0"
                        step="0.01"
                        placeholder={discountType === 'Percentage' ? '%' : formatPrice(0)}
                        value={discountValue}
                        onChange={event => setDiscountValue(event.target.value)}
                      />
                    </div>
                    <FieldErrors
                      messages={[
                        ...(fieldErrors?.['manualDiscountType'] ?? []),
                        ...(fieldErrors?.['manualDiscountValue'] ?? []),
                      ]}
                    />
                  </div>

                  <div className="field">
                    <span>Tip</span>
                    <div className="checkout-split-row">
                      <select
                        name="tipChoice"
                        aria-label="Tip"
                        value={tipMode === 'percentage' && tipPercentage !== null ? String(tipPercentage) : tipMode}
                        onChange={event => {
                          const choice = event.target.value
                          if (choice === 'none' || choice === 'custom') {
                            setTipMode(choice)
                            setTipPercentage(null)
                            saveTipChoice(null, null)
                            return
                          }
                          const percentage = Number(choice)
                          setTipMode('percentage')
                          setTipPercentage(percentage)
                          saveTipChoice(percentage, null)
                        }}
                      >
                        <option value="none">No tip</option>
                        {TIP_PERCENTAGE_OPTIONS.map(option => (
                          <option key={option} value={String(option)}>{option}%</option>
                        ))}
                        <option value="custom">Custom amount</option>
                      </select>
                      {tipMode === 'custom' && (
                        <input
                          type="number"
                          name="tipAmount"
                          aria-label="Custom tip amount"
                          min="0"
                          step="0.01"
                          placeholder={formatPrice(0)}
                          value={tipCustomInput}
                          onChange={event => setTipCustomInput(event.target.value)}
                          onBlur={commitCustomTip}
                          onKeyDown={event => {
                            if (event.key === 'Enter') {
                              commitCustomTip()
                            }
                          }}
                        />
                      )}
                    </div>
                    {tipMode === 'percentage' && tipPercentage !== null && (
                      <p className="row-subtext">
                        {tipPercentage}% of the pre-tip total ({formatMoney(currency, tipBase)})
                      </p>
                    )}
                    {tipFailure !== undefined && <p className="banner" role="alert">{tipFailure}</p>}
                    <FieldErrors
                      messages={[
                        ...(fieldErrors?.['tipPercentage'] ?? []),
                        ...(fieldErrors?.['tipAmount'] ?? []),
                      ]}
                    />
                  </div>
                </div>
              </div>

              <div className="checkout-pair">
                <section className="checkout-loyalty" aria-label="Checkout loyalty">
                  <div className="checkout-loyalty-head">
                    <h4>Loyalty</h4>
                    {hasCustomer && loyalty !== undefined && (
                      <span className={`checkout-loyalty-badge${loyalty.isEnabled ? ' is-on' : ''}`}>
                        {loyalty.isEnabled ? 'Active' : 'Off'}
                      </span>
                    )}
                  </div>
                  {!hasCustomer ? <p className="row-subtext">Link a registered customer to the invoice to earn or redeem loyalty points.</p> : <>
                    {quote.pending && <LoadingState label="Updating checkout quote…" />}
                    {quote.failure !== undefined && <ErrorState message={`Checkout quote failed: ${quote.failure} Review your discounts and redemption, then retry.`} onRetry={quote.reload} />}
                    {invalidPoints && <p className="banner" role="alert">Enter zero or a positive number of loyalty points.</p>}
                    {loyalty !== undefined && !loyalty.isEnabled && <p className="row-subtext">Loyalty program is disabled.</p>}
                    {loyalty !== undefined && loyalty.isEnabled && loyalty.unavailableReason !== null && <p className="row-subtext">{loyalty.unavailableReason}</p>}
                    {loyalty !== undefined && loyalty.isEnabled && <>
                      <div className="checkout-loyalty-stats">
                        <div className="checkout-loyalty-stat">
                          <span>Available</span>
                          <strong>{loyalty.availablePoints.toFixed(2)} pts</strong>
                          <small>Worth {formatMoney('AED', loyalty.availableValue)}</small>
                        </div>
                        <div className="checkout-loyalty-stat">
                          <span>Redeemable</span>
                          <strong>{loyalty.maximumRedeemablePoints.toFixed(2)} pts</strong>
                          <small>Up to {formatMoney('AED', loyalty.maximumDiscount)} off</small>
                        </div>
                        {preview !== undefined && (
                          <div className="checkout-loyalty-stat">
                            <span>Will earn</span>
                            <strong>+{preview.loyalty.pointsEarned.toFixed(2)} pts</strong>
                            <small>Excl. VAT and tips</small>
                          </div>
                        )}
                      </div>
                      <p className="checkout-loyalty-rules">
                        Min {loyalty.minimumRedemptionPoints.toFixed(2)} pts · up to {loyalty.maximumRedemptionPercentage}% of the invoice
                        {loyalty.minimumInvoiceAmount !== null && ` · invoices from ${formatMoney('AED', loyalty.minimumInvoiceAmount)}`}
                      </p>
                      {loyalty.allowPartialRedemption ? (
                        <div className="checkout-loyalty-redeem">
                          <label className="field">
                            <span>Loyalty points to redeem</span>
                            <input type="number" min="0" max={loyalty.maximumRedeemablePoints} step="0.01" value={pointsInput} onChange={event => setPointsInput(event.target.value)} />
                          </label>
                          <button type="button" className="button" disabled={loyalty.maximumRedeemablePoints <= 0} onClick={() => setPointsInput(String(loyalty.maximumRedeemablePoints))}>Use maximum</button>
                        </div>
                      ) : (
                        <div className="checkout-loyalty-redeem">
                          <p className="row-subtext">Full balance only: partial amounts are not allowed.</p>
                          <button type="button" className="button" disabled={loyalty.maximumRedeemablePoints <= 0 || loyalty.maximumRedeemablePoints !== loyalty.availablePoints} onClick={() => setPointsInput(String(loyalty.maximumRedeemablePoints))}>Redeem full balance</button>
                        </div>
                      )}
                    </>}
                    {pointsInput !== '0' && <button type="button" className="button checkout-loyalty-remove" onClick={() => setPointsInput('0')}>Remove loyalty redemption</button>}
                    <FieldErrors messages={fieldErrors?.['loyaltyPointsToRedeem']} />
                  </>}
                </section>

              <div className="checkout-card">
                <h3 className="checkout-card-title">Payment</h3>
                <div className="checkout-method-tiles" role="radiogroup" aria-label="Payment method">
                  {PAYMENT_METHODS.map(option => (
                    <label key={option} className="checkout-method-tile">
                      <input
                        type="radio"
                        name="paymentMethod"
                        value={option}
                        checked={method === option}
                        onChange={() => setMethod(option)}
                      />
                      <PaymentMethodIcon method={option} />
                      <span>{PAYMENT_METHOD_LABELS[option]}</span>
                    </label>
                  ))}
                </div>
                <FieldErrors messages={fieldErrors?.['paymentMethod']} />

                <div className="checkout-pay-grid">
                  <label className="field">
                    <span>Amount collected</span>
                    <input
                      type="number"
                      name="amount"
                      min="0"
                      step="0.01"
                      value={amount}
                      onChange={event => setAmountOverride(event.target.value)}
                    />
                    <FieldErrors messages={fieldErrors?.['amount']} />
                  </label>

                  <label className="field">
                    <span>{REFERENCE_LABELS[method]}</span>
                    <input
                      type="text"
                      name="reference"
                      value={reference}
                      onChange={event => setReference(event.target.value)}
                    />
                    <FieldErrors messages={fieldErrors?.['reference']} />
                  </label>
                </div>
              </div>
              </div>
            </div>

            <aside className="checkout-summary" aria-label="Checkout summary">
              <div className="checkout-summary-customer">
                <span className="checkout-summary-avatar" aria-hidden="true">
                  {customerLabel.trim().charAt(0).toUpperCase()}
                </span>
                <div>
                  <strong>{customerLabel}</strong>
                  <span>{record.invoiceNumber} · {record.items.length} {record.items.length === 1 ? 'item' : 'items'}</span>
                </div>
              </div>

              <dl className="receipt-totals checkout-summary-totals">
                <div>
                  <dt>Subtotal</dt>
                  <dd>{formatMoney(currency, subtotal)}</dd>
                </div>
                {bundleDiscount > 0 && (
                  <div>
                    <dt>{bundleName === null ? 'Bundle saving' : `Bundle saving (${bundleName})`}</dt>
                    <dd>−{formatMoney(currency, bundleDiscount)}</dd>
                  </div>
                )}
                {couponDiscount > 0 && (
                  <div>
                    <dt>{coupon === undefined ? 'Coupon' : `Coupon (${coupon.code})`}</dt>
                    <dd>−{formatMoney(currency, couponDiscount)}</dd>
                  </div>
                )}
                {manualDiscount > 0 && (
                  <div>
                    <dt>Manual discount</dt>
                    <dd>−{formatMoney(currency, manualDiscount)}</dd>
                  </div>
                )}
                {loyaltyDiscount > 0 && (
                  <div>
                    <dt>Loyalty discount</dt>
                    <dd>−{formatMoney(currency, loyaltyDiscount)}</dd>
                  </div>
                )}
                {!quoteBlocked && taxRate > 0 && (
                  <>
                    <div>
                      <dt>{pricesIncludeTax ? 'Total (VAT included)' : 'Total before VAT'}</dt>
                      <dd>{formatMoney(currency, total)}</dd>
                    </div>
                    <div>
                      <dt>{pricesIncludeTax ? `Includes VAT (${taxRate}%)` : `VAT (${taxRate}%)`}</dt>
                      <dd>
                        {pricesIncludeTax ? '' : '+'}
                        {formatMoney(currency, taxTotal)}
                      </dd>
                    </div>
                  </>
                )}
                {!quoteBlocked && tipTotal > 0 && (
                  <div>
                    <dt>
                      {tipMode === 'percentage' && tipPercentage !== null
                        ? `Tip (${tipPercentage}%)`
                        : 'Tip'}
                    </dt>
                    <dd>+{formatMoney(currency, tipTotal)}</dd>
                  </div>
                )}
              </dl>

              <div className="checkout-total-row">
                <span>To pay</span>
                <span className="checkout-total-value">{quoteBlocked ? 'Awaiting valid quote' : formatMoney(currency, payable)}</span>
              </div>

              {submitFailure !== undefined && (
                <p className="banner" role="alert">{submitFailure}</p>
              )}

              <div className="checkout-summary-actions">
                <button
                  type="button"
                  className="button button-primary"
                  disabled={submitting || couponBusy || quoteBlocked || linesPending}
                  onClick={completePayment}
                >
                  Complete Payment
                </button>
                <button type="button" className="button" onClick={onClose}>
                  Pay later
                </button>
                <p className="row-subtext">
                  Pay later keeps the bill as a draft in Billing; the tip stays saved, the coupon and discount are applied at payment.
                </p>
              </div>
            </aside>
          </section>
        )}

        {record !== undefined && record.status !== 'Draft' && receipt === undefined && (
          <LoadingState label="Loading receipt…" />
        )}

        {receipt !== undefined && (
          <ReceiptOverlay
            receipt={receipt}
            onDone={() => {
              setReceipt(undefined)
              onClose()
            }}
          />
        )}
      </div>
    </div>
  )
}

/** Simple line icons for the payment tiles; decorative, the label carries the meaning. */
function PaymentMethodIcon({ method }: { method: PaymentMethod }) {
  return (
    <svg className="checkout-method-icon" viewBox="0 0 24 24" aria-hidden="true">
      {method === 'Cash' && (
        <>
          <rect x="2.5" y="6" width="19" height="12" rx="2" />
          <circle cx="12" cy="12" r="2.6" />
          <path d="M6 9.5v5M18 9.5v5" />
        </>
      )}
      {method === 'Card' && (
        <>
          <rect x="2.5" y="5" width="19" height="14" rx="2" />
          <path d="M2.5 9.5h19M6 15h4" />
        </>
      )}
      {method === 'BankTransfer' && (
        <>
          <path d="M3 9.5L12 4l9 5.5" />
          <path d="M5 10v7M9.5 10v7M14.5 10v7M19 10v7M3 20h18" />
        </>
      )}
    </svg>
  )
}
