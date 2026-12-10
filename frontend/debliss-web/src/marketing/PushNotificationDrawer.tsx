import { useState } from 'react'
import { listCategories } from '../api/catalogue.ts'
import { ApiError, describeFailure } from '../api/client.ts'
import { fromLocalInput, getCampaign, listCampaigns, toLocalInput } from '../api/marketing.ts'
import {
  AUDIENCES,
  createPushNotification,
  deletePushNotification,
  getPushNotification,
  LINK_TARGETS,
  listPushDeliveries,
  previewPushAudience,
  PUSH_TOPICS,
  schedulePush,
  sendPushNow,
  sendTestPush,
  STATUS_LABELS,
  TOPIC_LABELS,
  unschedulePush,
  updatePushNotification,
} from '../api/push.ts'
import type { PushAudienceKind, PushLinkTarget, PushNotification, PushTopic } from '../api/push.ts'
import { ConfirmationDialog } from '../components/ConfirmationDialog.tsx'
import { DetailDrawer, DrawerHeader } from '../components/DetailDrawer.tsx'
import { ErrorState } from '../components/ErrorState.tsx'
import { FieldErrors } from '../components/FieldErrors.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { formatDateTime } from '../format.ts'
import { useAsync } from '../useAsync.ts'
import { EMPTY_PUSH_FORM, toForm, toRequest } from './pushForm.ts'
import type { PushForm } from './pushForm.ts'

const TITLE_MAX = 80
const MESSAGE_MAX = 240

/** How the notification reads on a phone's lock screen. */
export function PushPhonePreview({ title, message, imageUrl }: { title: string; message: string; imageUrl: string }) {
  const hasImage = /^https:\/\//.test(imageUrl.trim())

  return (
    <div className="push-phone" aria-label="Phone preview">
      <div className="push-phone-time">9:41</div>
      <div className="push-bubble">
        <div className="push-bubble-head">
          <span className="push-app-icon" aria-hidden="true">DB</span>
          <span className="push-app-name">DE BLISS</span>
          <span className="push-app-when">now</span>
        </div>
        <div className="push-bubble-body">
          <div className="push-bubble-text">
            <strong>{title.trim() === '' ? 'Notification title' : title}</strong>
            <p>{message.trim() === '' ? 'Your message appears here.' : message}</p>
          </div>
          {hasImage && <img className="push-bubble-image" src={imageUrl.trim()} alt="" />}
        </div>
      </div>
    </div>
  )
}

interface PushNotificationDrawerProps {
  /** Null for a new notification. */
  notificationId: string | null
  /** Starting values for a new notification, e.g. from a campaign's Announce button. */
  prefill?: Partial<PushForm>
  onClose: () => void
  /** Anything saved, sent, scheduled or deleted: the list reloads. */
  onChanged: () => void
}

/**
 * One push notification: a draft is edited beside its phone preview and the
 * live audience count; from there it can be tested on one account, scheduled
 * or sent now after confirming the device count. Anything that has left the
 * draft state is read-only and shows its delivery report.
 */
export function PushNotificationDrawer({ notificationId, prefill, onClose, onChanged }: PushNotificationDrawerProps) {
  const [savedId, setSavedId] = useState<string | null>(notificationId)
  const [current, setCurrent] = useState<PushNotification>()
  const loaded = useAsync(
    () => (savedId === null || current !== undefined ? Promise.resolve(undefined) : getPushNotification(savedId)),
    [savedId],
  )
  const notification = current ?? loaded.data
  const [edits, setEdits] = useState<PushForm | null>(null)
  const form: PushForm = edits ?? (notification !== undefined ? toForm(notification) : { ...EMPTY_PUSH_FORM, ...prefill })
  const isNew = savedId === null
  const editable = isNew || notification?.status === 'Draft'
  const dirty = isNew || edits !== null

  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [failure, setFailure] = useState<string>()
  const [notice, setNotice] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [confirm, setConfirm] = useState<'send' | 'delete' | null>(null)
  const [testNumber, setTestNumber] = useState('')
  const [scheduleAt, setScheduleAt] = useState(() => toLocalInput(new Date(Date.now() + 60 * 60 * 1000).toISOString()))
  const [deliveryFilter, setDeliveryFilter] = useState<'all' | 'Failed'>('all')

  const campaigns = useAsync(() => (editable ? listCampaigns() : Promise.resolve([])), [editable])
  const categories = useAsync(() => (editable ? listCategories() : Promise.resolve([])), [editable])
  const campaign = useAsync(
    () => (form.campaignId === '' ? Promise.resolve(null) : getCampaign(form.campaignId)),
    [form.campaignId],
  )

  const audienceReady =
    editable
    && (form.audienceKind !== 'BookedCategories' || form.audienceCategoryIds.length > 0)
    && (form.audienceKind !== 'NotVisitedFor' || Number(form.audienceInactiveDays) >= 7)
  const audienceKey = `${form.topic}|${form.audienceKind}|${form.audienceCategoryIds.join(',')}|${form.audienceInactiveDays}`
  const audience = useAsync(
    () => {
      if (!audienceReady) {
        return Promise.resolve(null)
      }

      const body = toRequest(form)
      return previewPushAudience({
        topic: body.topic,
        audienceKind: body.audienceKind,
        audienceCategoryIds: body.audienceCategoryIds,
        audienceInactiveDays: body.audienceInactiveDays,
      })
    },
    [audienceKey, audienceReady],
  )

  const deliveries = useAsync(
    () => (notification === undefined || editable
      ? Promise.resolve([])
      : listPushDeliveries(notification.id, deliveryFilter === 'all' ? undefined : deliveryFilter)),
    [notification?.id, notification?.status, deliveryFilter, editable],
  )

  const set = <K extends keyof PushForm>(key: K, value: PushForm[K]) => setEdits({ ...form, [key]: value })

  const handle = (error: unknown) => {
    if (error instanceof ApiError && Object.keys(error.errors).length > 0) {
      setFieldErrors(error.errors)
      setFailure(Object.values(error.errors)[0]?.[0])
    } else {
      setFailure(describeFailure(error))
    }
  }

  const accept = (saved: PushNotification) => {
    setCurrent(saved)
    setSavedId(saved.id)
    setEdits(null)
    setFieldErrors({})
    onChanged()
  }

  /** Saves pending edits first, so test, schedule and send always use what is on screen. */
  const saveIfNeeded = async (): Promise<PushNotification> => {
    if (!dirty && notification !== undefined) {
      return notification
    }

    const body = toRequest(form)
    const saved = savedId === null ? await createPushNotification(body) : await updatePushNotification(savedId, body)
    accept(saved)
    return saved
  }

  const act = async (work: () => Promise<void>) => {
    setFailure(undefined)
    setNotice(undefined)
    setFieldErrors({})
    setBusy(true)
    try {
      await work()
    } catch (error) {
      handle(error)
    } finally {
      setBusy(false)
      setConfirm(null)
    }
  }

  const save = () => act(async () => {
    await saveIfNeeded()
    setNotice('Draft saved.')
  })

  const test = () => act(async () => {
    const saved = await saveIfNeeded()
    const result = await sendTestPush(saved.id, testNumber)
    setNotice(result.failed === 0
      ? `Test sent to ${result.submitted} phone${result.submitted === 1 ? '' : 's'}.`
      : `Test reached ${result.submitted} of ${result.devices} phones. ${result.errors.join(' ')}`)
  })

  const schedule = () => act(async () => {
    const when = fromLocalInput(scheduleAt)
    if (when === null) {
      setFieldErrors({ scheduledFor: ['Choose when to send it.'] })
      return
    }

    const saved = await saveIfNeeded()
    accept(await schedulePush(saved.id, when))
    setNotice(`Scheduled for ${formatDateTime(when)}.`)
  })

  const sendNow = (devices: number) => act(async () => {
    const saved = await saveIfNeeded()
    accept(await sendPushNow(saved.id, devices))
    setNotice('Queued. It goes out within a minute.')
  })

  const unschedule = () => act(async () => {
    if (notification !== undefined) {
      accept(await unschedulePush(notification.id))
      setNotice('Back to draft.')
    }
  })

  const remove = () => act(async () => {
    if (notification !== undefined) {
      await deletePushNotification(notification.id)
      onChanged()
      onClose()
    }
  })

  if (loaded.failure !== undefined) {
    return (
      <DetailDrawer label="Push notification" onClose={onClose}>
        <ErrorState message={loaded.failure} onRetry={loaded.reload} />
      </DetailDrawer>
    )
  }

  if (!isNew && notification === undefined) {
    return (
      <DetailDrawer label="Push notification" onClose={onClose}>
        <LoadingState label="Loading notification…" />
      </DetailDrawer>
    )
  }

  const offers = campaign.data?.offers ?? []
  const devices = audience.data?.devices ?? null
  const title = isNew ? 'New push notification' : form.title || 'Push notification'

  return (
    <DetailDrawer label="Push notification" onClose={onClose} panelClassName="push-drawer">
      <DrawerHeader
        title={title}
        subtitle={
          <>
            <span className={`pill push-status-${notification?.status ?? 'Draft'}`}>
              {STATUS_LABELS[notification?.status ?? 'Draft']}
            </span>
            {notification?.scheduledFor != null && notification.status === 'Scheduled' && (
              <span> · goes out {formatDateTime(notification.scheduledFor)}</span>
            )}
            {notification?.completedAt != null && <span> · finished {formatDateTime(notification.completedAt)}</span>}
          </>
        }
        actions={
          editable ? (
            <button type="button" className="button" onClick={() => void save()} disabled={busy || !dirty}>
              {busy ? 'Working…' : 'Save draft'}
            </button>
          ) : notification?.status === 'Scheduled' ? (
            <button type="button" className="button" onClick={() => void unschedule()} disabled={busy}>
              Unschedule
            </button>
          ) : undefined
        }
      />

      <div className="push-body">
        {failure !== undefined && <p className="banner" role="alert">{failure}</p>}
        {notice !== undefined && <p className="push-notice" role="status">{notice}</p>}
        {notification?.failureReason != null && <p className="banner">{notification.failureReason}</p>}
        {notification !== undefined && notification.recentCampaignSends > 0 && (
          <p className="push-warn">
            {notification.campaignName ?? 'This campaign'} was already announced {notification.recentCampaignSends} time
            {notification.recentCampaignSends === 1 ? '' : 's'} in the last 7 days. Avoid sending again for small changes.
          </p>
        )}

        <div className="push-layout">
          <div className="push-main">
            {editable ? (
              <div className="form push-form" aria-label="Notification content">
                <label className="field field-wide">
                  <span>Title <small className="push-count">{form.title.length}/{TITLE_MAX}</small></span>
                  <input value={form.title} maxLength={TITLE_MAX} placeholder="e.g. Flash sale: 30% off facials" onChange={event => set('title', event.target.value)} />
                  <FieldErrors messages={fieldErrors.title} />
                </label>

                <label className="field field-wide">
                  <span>Message <small className="push-count">{form.message.length}/{MESSAGE_MAX}</small></span>
                  <textarea rows={3} maxLength={MESSAGE_MAX} value={form.message} placeholder="Only today until 8 PM. Book in the app." onChange={event => set('message', event.target.value)} />
                  <FieldErrors messages={fieldErrors.message} />
                </label>

                <label className="field">
                  <span>About</span>
                  <select value={form.topic} onChange={event => set('topic', event.target.value as PushTopic)}>
                    {PUSH_TOPICS.map(group => (
                      <optgroup key={group.group} label={group.group}>
                        {group.options.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
                      </optgroup>
                    ))}
                  </select>
                  <FieldErrors messages={fieldErrors.topic} />
                </label>

                <label className="field">
                  <span>Image (optional)</span>
                  <input type="url" inputMode="url" placeholder="https://…" value={form.imageUrl} onChange={event => set('imageUrl', event.target.value)} />
                  <FieldErrors messages={fieldErrors.imageUrl} />
                </label>

                <label className="field">
                  <span>Who receives it</span>
                  <select value={form.audienceKind} onChange={event => set('audienceKind', event.target.value as PushAudienceKind)}>
                    {AUDIENCES.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
                  </select>
                  <FieldErrors messages={fieldErrors.audienceKind} />
                </label>

                {form.audienceKind === 'NotVisitedFor' && (
                  <label className="field">
                    <span>No visit for at least (days)</span>
                    <input type="number" min={7} max={730} className="numeric" value={form.audienceInactiveDays} onChange={event => set('audienceInactiveDays', event.target.value)} />
                    <FieldErrors messages={fieldErrors.audienceInactiveDays} />
                  </label>
                )}

                {form.audienceKind === 'BookedCategories' && (
                  <fieldset className="field field-wide push-categories">
                    <legend>Booked any of these</legend>
                    {(categories.data ?? []).filter(category => category.isActive).map(category => (
                      <label key={category.id} className="checkbox">
                        <input
                          type="checkbox"
                          checked={form.audienceCategoryIds.includes(category.id)}
                          onChange={event => set('audienceCategoryIds', event.target.checked
                            ? [...form.audienceCategoryIds, category.id]
                            : form.audienceCategoryIds.filter(id => id !== category.id))}
                        />
                        {category.name}
                      </label>
                    ))}
                    <FieldErrors messages={fieldErrors.audienceCategoryIds} />
                  </fieldset>
                )}

                <label className="field">
                  <span>Related campaign</span>
                  <select
                    value={form.campaignId}
                    onChange={event => setEdits({ ...form, campaignId: event.target.value, campaignOfferId: '' })}
                  >
                    <option value="">None</option>
                    {(campaigns.data ?? []).filter(item => item.status !== 'Archived').map(item => (
                      <option key={item.id} value={item.id}>{item.name} ({item.status})</option>
                    ))}
                  </select>
                  <FieldErrors messages={fieldErrors.campaignId} />
                </label>

                {form.campaignId !== '' && (
                  <label className="field">
                    <span>Offer (optional)</span>
                    <select value={form.campaignOfferId} onChange={event => set('campaignOfferId', event.target.value)}>
                      <option value="">Whole campaign</option>
                      {offers.map(offer => <option key={offer.id} value={offer.id}>{offer.title}</option>)}
                    </select>
                    <FieldErrors messages={fieldErrors.campaignOfferId} />
                  </label>
                )}

                <label className="field">
                  <span>Opens in the app</span>
                  <select value={form.linkTarget} onChange={event => set('linkTarget', event.target.value as PushLinkTarget)}>
                    {LINK_TARGETS.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
                  </select>
                  {form.linkTarget === 'Campaign' && form.campaignId === '' && <small className="mk-hint">Choose the related campaign.</small>}
                  {form.linkTarget === 'Offer' && form.campaignOfferId === '' && <small className="mk-hint">Choose the campaign and its offer.</small>}
                  <FieldErrors messages={fieldErrors.linkTarget ?? fieldErrors.linkTargetId} />
                </label>
              </div>
            ) : (
              notification !== undefined && (
                <dl className="push-facts">
                  <div><dt>About</dt><dd>{TOPIC_LABELS[notification.topic] ?? notification.topic}</dd></div>
                  <div><dt>Audience</dt><dd>{AUDIENCES.find(option => option.value === notification.audienceKind)?.label}</dd></div>
                  <div><dt>Opens</dt><dd>{LINK_TARGETS.find(option => option.value === notification.linkTarget)?.label}{notification.campaignOfferTitle !== null ? ` · ${notification.campaignOfferTitle}` : ''}</dd></div>
                  <div><dt>Campaign</dt><dd>{notification.campaignName ?? '—'}</dd></div>
                  <div><dt>Created</dt><dd>{formatDateTime(notification.createdAt)}{notification.createdByName !== null ? ` by ${notification.createdByName}` : ''}</dd></div>
                </dl>
              )
            )}
          </div>

          <aside className="push-side">
            <PushPhonePreview title={form.title} message={form.message} imageUrl={form.imageUrl} />
            {editable && (
              <p className="push-audience" aria-live="polite">
                {!audienceReady ? 'Finish choosing the audience to see who it reaches.'
                  : audience.data == null ? 'Counting…'
                    : <>Reaches <strong>{audience.data.customers}</strong> customer{audience.data.customers === 1 ? '' : 's'} on <strong>{audience.data.devices}</strong> phone{audience.data.devices === 1 ? '' : 's'}</>}
              </p>
            )}
          </aside>
        </div>

        {editable && (
          <div className="push-actions">
            <div className="push-action">
              <h4>Send a test</h4>
              <p className="mk-hint">Goes only to the phones signed in with this mobile number, marked [Test].</p>
              <div className="push-inline">
                <input aria-label="Test mobile number" placeholder="+971 50 123 4567" value={testNumber} onChange={event => setTestNumber(event.target.value)} />
                <button type="button" className="button" disabled={busy || testNumber.trim() === ''} onClick={() => void test()}>Send test</button>
              </div>
              <FieldErrors messages={fieldErrors.mobileNumber} />
            </div>

            <div className="push-action">
              <h4>Schedule</h4>
              <p className="mk-hint">The audience is worked out again when it goes out.</p>
              <div className="push-inline">
                <input type="datetime-local" aria-label="Send at" value={scheduleAt} onChange={event => setScheduleAt(event.target.value)} />
                <button type="button" className="button" disabled={busy} onClick={() => void schedule()}>Schedule</button>
              </div>
              <FieldErrors messages={fieldErrors.scheduledFor} />
            </div>

            <div className="push-action push-action-send">
              <h4>Send now</h4>
              <p className="mk-hint">You confirm the number of phones before it goes.</p>
              <div className="push-inline">
                <button type="button" className="button button-primary" disabled={busy || devices === null || devices === 0} onClick={() => setConfirm('send')}>
                  Send now
                </button>
                {!isNew && (
                  <button type="button" className="button is-danger" disabled={busy} onClick={() => setConfirm('delete')}>Delete draft</button>
                )}
              </div>
              <FieldErrors messages={fieldErrors.confirmedDevices ?? fieldErrors.audience} />
            </div>
          </div>
        )}

        {!editable && notification !== undefined && (
          <>
            <div className="push-stats" aria-label="Delivery figures">
              <div><span>Targeted phones</span><strong>{notification.stats.targeted}</strong></div>
              <div><span>Accepted by Expo</span><strong>{notification.stats.submitted + notification.stats.confirmed}</strong></div>
              <div><span>Confirmed by Apple/Google</span><strong>{notification.stats.confirmed}</strong></div>
              <div className={notification.stats.failed + notification.stats.unknown > 0 ? 'push-stat-bad' : undefined}>
                <span>Failed / unclear</span><strong>{notification.stats.failed + notification.stats.unknown}</strong>
              </div>
              <div><span>Opened</span><strong>{notification.stats.opened}</strong></div>
            </div>
            <p className="mk-hint">
              Accepted means Expo took it for delivery, not that the customer saw it. Opens count only taps the app reports.
            </p>

            <div className="mk-tabs" role="tablist">
              <button type="button" role="tab" aria-selected={deliveryFilter === 'all'} className={deliveryFilter === 'all' ? 'mk-tab mk-tab-on' : 'mk-tab'} onClick={() => setDeliveryFilter('all')}>All deliveries</button>
              <button type="button" role="tab" aria-selected={deliveryFilter === 'Failed'} className={deliveryFilter === 'Failed' ? 'mk-tab mk-tab-on' : 'mk-tab'} onClick={() => setDeliveryFilter('Failed')}>Failed</button>
            </div>
            {deliveries.data === undefined && deliveries.failure === undefined && <LoadingState label="Loading deliveries…" />}
            {deliveries.failure !== undefined && <ErrorState message={deliveries.failure} onRetry={deliveries.reload} />}
            {deliveries.data !== undefined && deliveries.data.length === 0 && <p className="mk-note">No deliveries to show.</p>}
            {deliveries.data !== undefined && deliveries.data.length > 0 && (
              <table className="grid push-deliveries">
                <thead>
                  <tr>
                    <th scope="col">Customer</th>
                    <th scope="col">Phone</th>
                    <th scope="col">Result</th>
                    <th scope="col">Opened</th>
                  </tr>
                </thead>
                <tbody>
                  {deliveries.data.map(delivery => (
                    <tr key={delivery.id}>
                      <th scope="row">{delivery.customerName}{delivery.isTest ? ' (test)' : ''}</th>
                      <td>{delivery.platform === 'Ios' ? 'iPhone' : 'Android'}</td>
                      <td>
                        {delivery.status}
                        {delivery.errorCode !== null && <small className="push-error"> · {delivery.errorCode}</small>}
                      </td>
                      <td>{delivery.openedAt !== null ? formatDateTime(delivery.openedAt) : '—'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </>
        )}
      </div>

      {confirm === 'send' && devices !== null && (
        <ConfirmationDialog
          title="Send this notification now?"
          confirmLabel={`Send to ${devices} phone${devices === 1 ? '' : 's'}`}
          busy={busy}
          onConfirm={() => void sendNow(devices)}
          onCancel={() => setConfirm(null)}
        >
          <p>
            “{form.title}” goes to <strong>{devices}</strong> phone{devices === 1 ? '' : 's'} ({audience.data?.customers} customer
            {audience.data?.customers === 1 ? '' : 's'}) within a minute. It cannot be called back once sent.
          </p>
        </ConfirmationDialog>
      )}

      {confirm === 'delete' && (
        <ConfirmationDialog
          title="Delete this draft?"
          confirmLabel="Delete draft"
          busy={busy}
          onConfirm={() => void remove()}
          onCancel={() => setConfirm(null)}
        >
          <p>The draft is removed from the list. Nothing was sent.</p>
        </ConfirmationDialog>
      )}
    </DetailDrawer>
  )
}
