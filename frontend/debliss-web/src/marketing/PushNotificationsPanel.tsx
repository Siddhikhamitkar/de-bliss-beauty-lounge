import { useState } from 'react'
import { listPushNotifications, STATUS_LABELS, TOPIC_LABELS } from '../api/push.ts'
import { EmptyState } from '../components/EmptyState.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDateTime } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { PushNotificationDrawer } from './PushNotificationDrawer.tsx'
import type { PushForm } from './pushForm.ts'

interface PushNotificationsPanelProps {
  /** Opens a new notification straight away, e.g. from a campaign's Announce button. */
  initialPrefill?: Partial<PushForm>
}

/** Marketing → Push notifications: the history with figures, and drafts to finish. */
export function PushNotificationsPanel({ initialPrefill }: PushNotificationsPanelProps) {
  const [revision, setRevision] = useState(0)
  const [open, setOpen] = useState<{ id: string | null; prefill?: Partial<PushForm> } | null>(
    initialPrefill !== undefined ? { id: null, prefill: initialPrefill } : null,
  )
  const list = useAsync(() => listPushNotifications(), [revision])

  return (
    <div className="push-panel">
      <div className="push-panel-head">
        <p className="mk-note">
          Sent from the server to customers who allowed notifications in the app. Marketing goes only to customers who switched promotions on.
        </p>
        <button type="button" className="button button-primary" onClick={() => setOpen({ id: null })}>
          New notification
        </button>
      </div>

      {list.failure !== undefined && <ErrorState message={list.failure} onRetry={list.reload} />}
      {list.data === undefined && list.failure === undefined && <LoadingState label="Loading notifications…" />}
      {list.data !== undefined && list.data.length === 0 && (
        <EmptyState>No push notifications yet. Write one, send yourself a test, then schedule or send it.</EmptyState>
      )}
      {list.data !== undefined && list.data.length > 0 && (
        <table className="grid">
          <thead>
            <tr>
              <th scope="col">Notification</th>
              <th scope="col">About</th>
              <th scope="col">Status</th>
              <th scope="col">When</th>
              <th scope="col" className="numeric">Phones</th>
              <th scope="col" className="numeric">Accepted</th>
              <th scope="col" className="numeric">Failed</th>
              <th scope="col" className="numeric">Opened</th>
            </tr>
          </thead>
          <tbody>
            {list.data.map(item => (
              <tr key={item.id} className="row-clickable" onClick={() => setOpen({ id: item.id })}>
                <th scope="row">
                  <button type="button" className="mk-link" onClick={() => setOpen({ id: item.id })}>{item.title}</button>
                  {item.campaignName !== null && <small className="push-sub">{item.campaignName}</small>}
                </th>
                <td>{TOPIC_LABELS[item.topic] ?? item.topic}</td>
                <td><span className={`pill push-status-${item.status}`}>{STATUS_LABELS[item.status]}</span></td>
                <td>{formatDateTime(item.completedAt ?? item.scheduledFor ?? item.createdAt)}</td>
                <td className="numeric">{item.status === 'Draft' ? '—' : item.stats.targeted}</td>
                <td className="numeric">{item.stats.submitted + item.stats.confirmed}</td>
                <td className="numeric">{item.stats.failed + item.stats.unknown}</td>
                <td className="numeric">{item.stats.opened}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {open !== null && (
        <PushNotificationDrawer
          key={open.id ?? 'new'}
          notificationId={open.id}
          prefill={open.prefill}
          onClose={() => setOpen(null)}
          onChanged={() => setRevision(value => value + 1)}
        />
      )}
    </div>
  )
}
