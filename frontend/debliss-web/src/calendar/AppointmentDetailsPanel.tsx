import { useState } from 'react'
import { describeFailure } from '../api/client.ts'
import type { Appointment } from '../api/contracts.ts'
import { getAppointmentReminders } from '../api/reminders.ts'
import type { AppointmentReminder } from '../api/reminders.ts'
import { getAppointment, setAppointmentStatus } from '../api/scheduling.ts'
import { ErrorState } from '../components/ErrorState.tsx'
import { RowActionMenu } from '../components/RowActionMenu.tsx'
import type { RowAction } from '../components/RowActionMenu.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDateTime, formatDuration, formatPrice } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { formatClock, minutesOfDay, parseDayKey, dayKeyOf } from './calendarTime.ts'

interface AppointmentDetailsPanelProps {
  appointmentId: string
  onClose: () => void
  /** The calendar refreshes after any action lands. */
  onChanged: () => void
  /** Edit (change services/staff/time in full) opens the booking dialog. */
  onEdit: (appointment: Appointment) => void
  /** Checkout opens the billing screen for a completed visit. */
  onCheckout: (appointment: Appointment) => void
}

/** Target status → the verb a receptionist would say. */
const STATUS_ACTION_LABELS: Record<string, string> = {
  Confirmed: 'Confirm',
  CheckedIn: 'Check in',
  InProgress: 'Start',
  Completed: 'Complete',
  Cancelled: 'Cancel',
  NoShow: 'No show',
}

/** Status as the desk says it, for the badge in the drawer's header. */
const STATUS_LABELS: Record<string, string> = {
  Pending: 'Pending',
  Confirmed: 'Confirmed',
  CheckedIn: 'Checked in',
  InProgress: 'In progress',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
  NoShow: 'No show',
  Waitlisted: 'Waitlisted',
}

/** The transitions the backend allows out of each status; anything else is not offered. */
const ALLOWED_TRANSITIONS: Record<string, readonly string[]> = {
  Pending: ['Confirmed', 'Cancelled'],
  Confirmed: ['CheckedIn', 'Cancelled', 'NoShow'],
  CheckedIn: ['InProgress', 'Cancelled'],
  InProgress: ['Completed'],
  Waitlisted: ['Confirmed', 'Cancelled'],
}

/** The one line each reminder row shows after its status pill. */
function reminderTiming(reminder: AppointmentReminder): string {
  switch (reminder.status) {
    case 'Sent':
      return reminder.sentAt === null ? 'Sent' : `Sent ${formatDateTime(reminder.sentAt)}`
    case 'Pending':
      return `Scheduled ${formatDateTime(reminder.scheduledAt)}`
    case 'Failed':
      return reminder.lastAttemptAt === null
        ? 'Failed'
        : `Failed · last attempt ${formatDateTime(reminder.lastAttemptAt)}`
    case 'Cancelled':
    case 'Skipped':
      return reminder.failureReason ?? 'Not sent'
  }
}

/**
 * The booking's side panel: who, what, when, how much, and the quick actions
 * that move the visit along its day. It slides over the grid — details never
 * navigate away from the schedule.
 */
export function AppointmentDetailsPanel({
  appointmentId,
  onClose,
  onChanged,
  onEdit,
  onCheckout,
}: AppointmentDetailsPanelProps) {
  const appointment = useAsync(() => getAppointment(appointmentId), [appointmentId])
  const reminders = useAsync(() => getAppointmentReminders(appointmentId), [appointmentId])
  const [actionFailure, setActionFailure] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [reasonFor, setReasonFor] = useState<string | null>(null)
  const [reason, setReason] = useState('')

  function transition(target: string) {
    if (appointment.data === undefined) {
      return
    }

    setBusy(true)
    setActionFailure(undefined)

    setAppointmentStatus(appointment.data.id, {
      status: target,
      reason: target === 'Cancelled' || target === 'NoShow' ? reason || null : null,
    })
      .then(() => {
        setReasonFor(null)
        setReason('')
        appointment.reload()
        reminders.reload()
        onChanged()
      })
      .catch((error: unknown) => setActionFailure(describeFailure(error)))
      .finally(() => setBusy(false))
  }

  const current = appointment.data
  const bundleName = current?.bundleName ?? null
  const bundlePrice = current?.bundlePrice ?? null

  const transitions = current === undefined ? [] : (ALLOWED_TRANSITIONS[current.status] ?? [])
  // One loud button moves the visit forward; everything else waits in the menu.
  const primaryTarget = transitions.find(target => target !== 'Cancelled' && target !== 'NoShow')
  const menuActions: RowAction[] = current === undefined ? [] : [
    ...transitions
      .filter(target => target !== primaryTarget)
      .map(target => ({
        label: STATUS_ACTION_LABELS[target],
        isDanger: target === 'Cancelled' || target === 'NoShow',
        onSelect: () =>
          target === 'Cancelled' || target === 'NoShow'
            ? setReasonFor(target)
            : transition(target),
      })),
    { label: 'Edit', onSelect: () => onEdit(current) },
  ]

  const startsAt = current === undefined ? undefined : new Date(current.startsAt)
  // Lines run back to back from the booking start, the way the backend applies them.
  const lineStarts = (current?.services ?? []).reduce<number[]>(
    (starts, _line, index, lines) => [
      ...starts,
      index === 0
        ? (startsAt === undefined ? 0 : minutesOfDay(startsAt))
        : starts[index - 1] + lines[index - 1].durationMinutes,
    ],
    [],
  )

  return (
    <div className="cal-backdrop" onClick={onClose}>
      <div className="cal-drawer-shell" onClick={event => event.stopPropagation()}>
        <button type="button" className="cal-drawer-close" aria-label="Close details" onClick={onClose}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" /></svg>
        </button>

        <aside
          className="cal-details"
          role="dialog"
          aria-modal="true"
          aria-label="Appointment details"
        >
          {appointment.failure !== undefined && (
            <div className="cal-drawer-message">
              <ErrorState message={appointment.failure} onRetry={appointment.reload} />
            </div>
          )}

          {current === undefined && appointment.failure === undefined && (
            <div className="cal-drawer-message">
              <LoadingState label="Loading appointment…" />
            </div>
          )}

          {current !== undefined && startsAt !== undefined && (
            <>
              <section className="cal-drawer-client" aria-label="Customer">
                <div className="cal-drawer-identity">
                  <span className="cal-drawer-avatar" aria-hidden="true">
                    {current.customerName.trim().charAt(0).toUpperCase()}
                  </span>
                  <h3>{current.customerName}</h3>
                  {current.customerPhone !== null && (
                    <p className="cal-details-phone">{current.customerPhone}</p>
                  )}
                </div>

                <ul className="cal-drawer-facts">
                  <li>
                    <span className="cal-drawer-fact-label">Booked via</span>
                    <span>{current.source}</span>
                  </li>
                  <li>
                    <span className="cal-drawer-fact-label">Created</span>
                    <span>{formatDateTime(current.createdAt)}</span>
                  </li>
                </ul>

                {current.notes !== null && current.notes !== '' && (
                  <div className="cal-details-notes">
                    <h4>Notes</h4>
                    <p>{current.notes}</p>
                  </div>
                )}

                {current.cancellationReason !== null && current.cancellationReason !== '' && (
                  <div className="cal-details-notes">
                    <h4>Cancellation reason</h4>
                    <p>{current.cancellationReason}</p>
                  </div>
                )}

                <div className="cal-details-reminders">
                  <h4>WhatsApp reminders</h4>
                  {reminders.failure !== undefined && (
                    <ErrorState message={reminders.failure} onRetry={reminders.reload} />
                  )}
                  {reminders.data !== undefined && reminders.data.length === 0 && (
                    <p className="cal-details-hint">
                      Nothing scheduled — reminders are created when the booking is confirmed.
                    </p>
                  )}
                  {reminders.data !== undefined && reminders.data.length > 0 && (
                    <ul className="cal-details-reminder-list">
                      {reminders.data.map(reminder => (
                        <li key={reminder.id}>
                          <span className={`pill status-pill status-${reminder.status}`}>
                            {reminder.status}
                          </span>
                          <span className="cal-details-reminder-type">{reminder.reminderType}</span>
                          <span className="cal-details-reminder-when">{reminderTiming(reminder)}</span>
                          {reminder.status === 'Failed' && reminder.failureReason !== null && (
                            <span className="reminder-failure">{reminder.failureReason}</span>
                          )}
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              </section>

              <section className="cal-drawer-booking" aria-label="Booking">
                <header className="cal-drawer-hero">
                  <div>
                    <p className="cal-drawer-date">
                      {parseDayKey(dayKeyOf(startsAt)).toLocaleDateString(undefined, {
                        weekday: 'short',
                        day: 'numeric',
                        month: 'short',
                      })}
                    </p>
                    <p className="cal-drawer-time">
                      {current.actualStartedAt ? 'Booked ' : ''}
                      {formatClock(minutesOfDay(startsAt))} – {formatClock(minutesOfDay(new Date(current.endsAt)))}
                      {' · '}
                      {formatDuration(current.totalDurationMinutes)}
                    </p>
                    {current.actualStartedAt && (
                      <p className="cal-drawer-actual">
                        Started {formatClock(minutesOfDay(new Date(current.actualStartedAt)))}
                        {current.actualEndedAt
                          ? ` · Finished ${formatClock(minutesOfDay(new Date(current.actualEndedAt)))} · took ${formatDuration(
                              Math.max(1, Math.round(
                                (Date.parse(current.actualEndedAt) - Date.parse(current.actualStartedAt)) / 60_000,
                              )),
                            )}`
                          : ' · in progress'}
                      </p>
                    )}
                  </div>
                  <span className={`cal-drawer-status status-${current.status}`}>
                    {STATUS_LABELS[current.status] ?? current.status}
                  </span>
                </header>

                <div className="cal-drawer-body">
                  <div className="cal-drawer-card cal-details-services">
                    <div className="cal-drawer-card-head">
                      <h4>{bundleName === null ? 'Services' : `Bundle · ${bundleName}`}</h4>
                      <span>{formatDuration(current.totalDurationMinutes)} total</span>
                    </div>
                    <ul>
                      {current.services.map((line, index) => {
                        return (
                          <li
                            key={`${line.serviceId}-${index}`}
                            style={line.staffColor === null ? {} : { borderLeftColor: line.staffColor }}
                          >
                            <span className="cal-details-service-name">
                              {line.serviceName}
                              <em>
                                {formatClock(lineStarts[index])} · {formatDuration(line.durationMinutes)} ·{' '}
                                {line.staffFirstName} {line.staffLastName}
                              </em>
                              {line.staffNote && (
                                <span className="cal-details-staff-note">Staff note: {line.staffNote}</span>
                              )}
                            </span>
                            <span className="cal-drawer-line-price">{formatPrice(line.unitPrice)}</span>
                          </li>
                        )
                      })}
                    </ul>
                    {bundleName !== null && bundlePrice !== null && current.totalPrice > bundlePrice && (
                      <p className="cal-details-saving">
                        Bundle saving {formatPrice(current.totalPrice - bundlePrice)} — the services above
                        are still performed and billed as one visit.
                      </p>
                    )}
                  </div>

                  {reasonFor !== null && (
                    <div className="cal-drawer-card cal-details-reason">
                      <label className="field">
                        <span>Reason for {STATUS_ACTION_LABELS[reasonFor].toLowerCase()}</span>
                        <textarea
                          rows={2}
                          value={reason}
                          onChange={event => setReason(event.target.value)}
                        />
                      </label>
                      <div className="dialog-actions">
                        <button type="button" className="button" onClick={() => setReasonFor(null)}>
                          Back
                        </button>
                        <button
                          type="button"
                          className="button button-primary"
                          disabled={busy}
                          onClick={() => transition(reasonFor)}
                        >
                          {STATUS_ACTION_LABELS[reasonFor]}
                        </button>
                      </div>
                    </div>
                  )}

                  {actionFailure !== undefined && (
                    <p className="banner" role="alert">{actionFailure}</p>
                  )}

                  {transitions.length > 0 && (
                    <p className="cal-details-hint">
                      Reschedule by dragging the booking on the grid, or edit to change services and
                      staff.
                    </p>
                  )}
                </div>

                <footer className="cal-drawer-foot">
                  <div className="cal-drawer-total">
                    <span>Total</span>
                    <strong>
                      {bundleName !== null && bundlePrice !== null ? (
                        <>
                          <span className="was-price">{formatPrice(current.totalPrice)}</span>
                          {formatPrice(bundlePrice)}
                        </>
                      ) : (
                        formatPrice(current.totalPrice)
                      )}
                    </strong>
                  </div>
                  <div className="cal-drawer-actions">
                    <RowActionMenu
                      label="More actions"
                      actions={menuActions}
                      triggerClassName="cal-drawer-more"
                    />
                    {current.status === 'Completed' ? (
                      <button
                        type="button"
                        className="button button-primary cal-drawer-main"
                        disabled={busy}
                        onClick={() => onCheckout(current)}
                      >
                        Checkout
                      </button>
                    ) : primaryTarget !== undefined ? (
                      <button
                        type="button"
                        className="button button-primary cal-drawer-main"
                        disabled={busy}
                        onClick={() => transition(primaryTarget)}
                      >
                        {STATUS_ACTION_LABELS[primaryTarget]}
                      </button>
                    ) : (
                      <button
                        type="button"
                        className="button cal-drawer-main"
                        disabled={busy}
                        onClick={() => onEdit(current)}
                      >
                        Edit
                      </button>
                    )}
                  </div>
                </footer>
              </section>
            </>
          )}
        </aside>
      </div>
    </div>
  )
}
