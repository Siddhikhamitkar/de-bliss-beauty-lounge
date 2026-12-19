import { useState } from 'react'
import { ApiError, describeFailure } from '../api/client.ts'
import { getService } from '../api/catalogue.ts'
import type { EligibleStaff } from '../api/contracts.ts'
import {
  acceptTimeRequest,
  announceTimeRequestsChanged,
  declineTimeRequest,
  listTimeRequests,
} from '../api/timeRequests.ts'
import type { TimeRequest } from '../api/timeRequests.ts'
import { EmptyState } from '../components/EmptyState.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { FieldErrors } from '../components/FieldErrors.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDateTime, formatDuration } from '../format.ts'
import { useAsync } from '../useAsync.ts'

/** A Date as the value a datetime-local input expects, in the browser's (the salon's) time. */
function toLocalInputValue(iso: string): string {
  const date = new Date(iso)
  const pad = (value: number) => String(value).padStart(2, '0')

  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

function timeLeft(expiresAt: string): string {
  const minutes = Math.max(0, Math.round((new Date(expiresAt).getTime() - Date.now()) / 60000))

  if (minutes < 60) {
    return `${minutes} min`
  }

  const hours = Math.floor(minutes / 60)

  return hours < 48 ? `${hours} h` : `${Math.floor(hours / 24)} days`
}

const STATUS_LABEL: Record<TimeRequest['status'], string> = {
  Pending: 'Waiting',
  Accepted: 'Booked',
  Declined: 'Declined',
  Expired: 'Expired',
  Cancelled: 'Cancelled by customer',
}

/**
 * "Can you fit me in?" requests from the website and app. Each one is a
 * customer asking for a time the online calendar showed as taken. Reception
 * accepts (choosing who does it, optionally moving the time; this books an
 * ordinary appointment, whose confirmation goes out as usual) or declines,
 * optionally with a short message the customer gets on their phone. A request
 * nobody answers closes by itself two hours before the time asked for.
 */
export function TimeRequestsPage() {
  const [showAnswered, setShowAnswered] = useState(false)
  const requests = useAsync(() => listTimeRequests(!showAnswered), [showAnswered])
  const [accepting, setAccepting] = useState<TimeRequest>()
  const [declining, setDeclining] = useState<TimeRequest>()

  function answered() {
    setAccepting(undefined)
    setDeclining(undefined)
    requests.reload()
    announceTimeRequestsChanged()
  }

  return (
    <section className="panel" aria-label="Time requests">
      <div className="panel-header">
        <div>
          <h2>Requests</h2>
          <p className="row-subtext">
            Customers asking to be fitted in at a time the online calendar shows as taken. Customers
            are told we reply within 2 hours during opening hours; unanswered requests close 2 hours
            before the time asked for.
          </p>
        </div>
        <label className="checkbox-field">
          <input
            type="checkbox"
            checked={showAnswered}
            onChange={event => setShowAnswered(event.target.checked)}
          />
          Show answered
        </label>
      </div>

      {requests.failure !== undefined && <ErrorState message={requests.failure} onRetry={requests.reload} />}

      {requests.data === undefined && requests.failure === undefined && <LoadingState label="Loading requests…" />}

      {requests.data !== undefined && requests.data.length === 0 && (
        <EmptyState>{showAnswered ? 'No requests yet.' : 'No requests waiting.'}</EmptyState>
      )}

      {requests.data !== undefined && requests.data.length > 0 && (
        <table className="grid">
          <thead>
            <tr>
              <th scope="col">Time asked for</th>
              <th scope="col">Service</th>
              <th scope="col">Customer</th>
              <th scope="col">Note</th>
              <th scope="col">Status</th>
              <th scope="col"><span className="visually-hidden">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            {requests.data.map(item => (
              <tr key={item.id}>
                <td>{formatDateTime(item.requestedStartsAt)}</td>
                <td>
                  {item.serviceName}
                  <div className="row-subtext">{formatDuration(item.durationMinutes)}</div>
                </td>
                <td>
                  {item.customerName}
                  {item.customerPhone !== null && <div className="row-subtext">{item.customerPhone}</div>}
                </td>
                <td>{item.note ?? '—'}</td>
                <td>
                  <span className={`pill status-pill time-request-${item.status}`}>{STATUS_LABEL[item.status]}</span>
                  {item.status === 'Pending' && (
                    <div className="row-subtext">Closes in {timeLeft(item.expiresAt)}</div>
                  )}
                  {item.status === 'Declined' && item.replyMessage !== null && (
                    <div className="row-subtext">“{item.replyMessage}”</div>
                  )}
                </td>
                <td>
                  {item.status === 'Pending' && (
                    <div className="row-actions">
                      <button type="button" className="button button-primary" onClick={() => setAccepting(item)}>
                        Accept
                      </button>
                      <button type="button" className="button" onClick={() => setDeclining(item)}>
                        Decline
                      </button>
                    </div>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {accepting !== undefined && (
        <AcceptDialog request={accepting} onCancel={() => setAccepting(undefined)} onDone={answered} />
      )}
      {declining !== undefined && (
        <DeclineDialog request={declining} onCancel={() => setDeclining(undefined)} onDone={answered} />
      )}
    </section>
  )
}

function AcceptDialog({
  request,
  onCancel,
  onDone,
}: {
  request: TimeRequest
  onCancel: () => void
  onDone: () => void
}) {
  const service = useAsync(() => getService(request.serviceId), [request.serviceId])
  const [staffId, setStaffId] = useState('')
  const [startsAt, setStartsAt] = useState(() => toLocalInputValue(request.requestedStartsAt))
  const [busy, setBusy] = useState(false)
  const [conflict, setConflict] = useState<string>()
  const [failure, setFailure] = useState<string>()
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>()

  const staff: EligibleStaff[] = (service.data?.eligibleStaff ?? []).filter(member => member.isActive)

  function submit(fitInAnyway: boolean) {
    setBusy(true)
    setFailure(undefined)
    setFieldErrors(undefined)

    const chosen = new Date(startsAt)
    const moved = chosen.getTime() !== new Date(request.requestedStartsAt).getTime()

    acceptTimeRequest(request.id, {
      staffId: staffId === '' ? null : staffId,
      startsAt: moved && !Number.isNaN(chosen.getTime()) ? chosen.toISOString() : null,
      fitInAnyway,
    })
      .then(onDone)
      .catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 409 && error.message.includes('not available')) {
          setConflict(error.message)
        } else if (error instanceof ApiError && Object.keys(error.errors).length > 0) {
          setFieldErrors(error.errors)
        } else {
          setFailure(describeFailure(error))
        }
      })
      .finally(() => setBusy(false))
  }

  return (
    <div className="dialog-backdrop" onClick={onCancel}>
      <div
        className="dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="accept-request-title"
        onClick={event => event.stopPropagation()}
      >
        <h3 id="accept-request-title">Book {request.customerName}</h3>
        <div className="dialog-body settings-form">
          <p className="row-subtext">
            {request.serviceName} · {formatDuration(request.durationMinutes)}. This books the appointment and the
            customer gets the usual confirmation.
          </p>

          <label className="field">
            <span>Who will do it</span>
            <select
              name="staffId"
              value={staffId}
              onChange={event => {
                setStaffId(event.target.value)
                setConflict(undefined)
              }}
              disabled={service.data === undefined}
            >
              <option value="">{service.data === undefined ? 'Loading…' : 'Choose a staff member'}</option>
              {staff.map(member => (
                <option key={member.staffId} value={member.staffId}>
                  {member.firstName} {member.lastName}
                </option>
              ))}
            </select>
            <FieldErrors messages={fieldErrors?.['staffId']} />
          </label>

          <label className="field">
            <span>Time</span>
            <input
              type="datetime-local"
              name="startsAt"
              step={900}
              value={startsAt}
              onChange={event => {
                setStartsAt(event.target.value)
                setConflict(undefined)
              }}
            />
            <FieldErrors messages={fieldErrors?.['startsAt']} />
          </label>

          {service.failure !== undefined && <p className="banner" role="alert">{service.failure}</p>}
          {failure !== undefined && <p className="banner" role="alert">{failure}</p>}
          {conflict !== undefined && (
            <p className="banner" role="alert">
              {conflict} Book anyway only if you can really fit the customer in (for example a short gap or a
              second chair).
            </p>
          )}
        </div>
        <div className="dialog-actions">
          <button type="button" className="button" onClick={onCancel} disabled={busy} autoFocus>
            Cancel
          </button>
          {conflict === undefined ? (
            <button type="button" className="button button-primary" onClick={() => submit(false)} disabled={busy}>
              {busy ? 'Booking…' : 'Book it'}
            </button>
          ) : (
            <button type="button" className="button button-primary" onClick={() => submit(true)} disabled={busy}>
              {busy ? 'Booking…' : 'Fit in anyway'}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}

function DeclineDialog({
  request,
  onCancel,
  onDone,
}: {
  request: TimeRequest
  onCancel: () => void
  onDone: () => void
}) {
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string>()

  function submit() {
    setBusy(true)
    setFailure(undefined)

    declineTimeRequest(request.id, message.trim() === '' ? null : message.trim())
      .then(onDone)
      .catch((error: unknown) => setFailure(describeFailure(error)))
      .finally(() => setBusy(false))
  }

  return (
    <div className="dialog-backdrop" onClick={onCancel}>
      <div
        className="dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="decline-request-title"
        onClick={event => event.stopPropagation()}
      >
        <h3 id="decline-request-title">Decline {request.customerName}’s request</h3>
        <div className="dialog-body settings-form">
          <label className="field">
            <span>Message to the customer (optional)</span>
            <textarea
              name="message"
              rows={3}
              maxLength={300}
              placeholder="e.g. Sorry, we're fully booked then. 3 PM is free if that suits you."
              value={message}
              onChange={event => setMessage(event.target.value)}
            />
          </label>
          <p className="row-subtext">
            The customer sees this in the app (and gets it as a notification if they allow them). Without a
            message they get a short “sorry, please choose another time”.
          </p>
          {failure !== undefined && <p className="banner" role="alert">{failure}</p>}
        </div>
        <div className="dialog-actions">
          <button type="button" className="button" onClick={onCancel} disabled={busy} autoFocus>
            Cancel
          </button>
          <button type="button" className="button button-primary" onClick={submit} disabled={busy}>
            {busy ? 'Sending…' : 'Decline'}
          </button>
        </div>
      </div>
    </div>
  )
}
