import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { PushNotification, PushNotificationSummary } from '../api/push.ts'
import * as push from '../api/push.ts'
import { PushNotificationsPanel } from './PushNotificationsPanel.tsx'

vi.mock('../api/push.ts', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/push.ts')>()),
  listPushNotifications: vi.fn(),
  getPushNotification: vi.fn(),
  createPushNotification: vi.fn(),
  updatePushNotification: vi.fn(),
  deletePushNotification: vi.fn(),
  previewPushAudience: vi.fn(),
  sendPushNow: vi.fn(),
  schedulePush: vi.fn(),
  unschedulePush: vi.fn(),
  sendTestPush: vi.fn(),
  listPushDeliveries: vi.fn(),
}))

vi.mock('../api/marketing.ts', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/marketing.ts')>()),
  listCampaigns: () => Promise.resolve([]),
  getCampaign: () => Promise.resolve(null),
}))

vi.mock('../api/catalogue.ts', () => ({
  listCategories: () => Promise.resolve([
    { id: 'cat-hair', name: 'Hair', description: null, sortOrder: 0, isActive: true, serviceCount: 3 },
  ]),
}))

const stats = { targeted: 0, pending: 0, submitted: 0, confirmed: 0, failed: 0, unknown: 0, opened: 0 }

function notification(overrides: Partial<PushNotification> = {}): PushNotification {
  return {
    id: 'push-1',
    title: 'Flash sale',
    message: '30% off facials today.',
    imageUrl: null,
    topic: 'FlashSale',
    category: 'Marketing',
    audienceKind: 'AllOptedIn',
    audienceCategoryIds: [],
    audienceInactiveDays: null,
    linkTarget: 'Offers',
    linkTargetId: null,
    linkPath: '/offers',
    campaignId: null,
    campaignName: null,
    campaignOfferId: null,
    campaignOfferTitle: null,
    status: 'Draft',
    scheduledFor: null,
    sendStartedAt: null,
    completedAt: null,
    failureReason: null,
    createdByName: 'Owner',
    createdAt: '2026-10-03T09:00:00Z',
    canEdit: true,
    stats,
    recentCampaignSends: 0,
    ...overrides,
  }
}

const summary = (overrides: Partial<PushNotificationSummary> = {}): PushNotificationSummary => ({
  id: 'push-1',
  title: 'Flash sale',
  topic: 'FlashSale',
  category: 'Marketing',
  status: 'Sent',
  scheduledFor: null,
  completedAt: '2026-10-03T10:00:00Z',
  campaignId: null,
  campaignName: null,
  stats: { ...stats, targeted: 12, submitted: 10, failed: 2, opened: 4 },
  createdAt: '2026-10-03T09:00:00Z',
  ...overrides,
})

describe('PushNotificationsPanel', () => {
  beforeEach(() => {
    vi.mocked(push.listPushNotifications).mockReset().mockResolvedValue([])
    vi.mocked(push.previewPushAudience).mockReset().mockResolvedValue({ customers: 9, devices: 11 })
    vi.mocked(push.createPushNotification).mockReset().mockResolvedValue(notification())
    vi.mocked(push.sendPushNow).mockReset().mockResolvedValue(notification({ status: 'Scheduled', canEdit: false }))
    vi.mocked(push.sendTestPush).mockReset().mockResolvedValue({ devices: 1, submitted: 1, failed: 0, errors: [] })
    vi.mocked(push.getPushNotification).mockReset()
    vi.mocked(push.listPushDeliveries).mockReset().mockResolvedValue([])
  })

  it('lists sent notifications with their figures', async () => {
    vi.mocked(push.listPushNotifications).mockResolvedValue([summary()])
    render(<PushNotificationsPanel />)

    const row = (await screen.findByRole('button', { name: 'Flash sale' })).closest('tr')!
    expect(row).toHaveTextContent('Sent')
    expect(row).toHaveTextContent('12')
    expect(row).toHaveTextContent('Flash sale')
  })

  it('shows the live audience and a phone preview while writing', async () => {
    const user = userEvent.setup()
    render(<PushNotificationsPanel />)

    await user.click(await screen.findByRole('button', { name: 'New notification' }))
    await user.type(screen.getByPlaceholderText(/Flash sale: 30% off/), 'Weekend glow')

    expect(await screen.findByText(/Reaches/)).toHaveTextContent('Reaches 9 customers on 11 phones')
    expect(within(screen.getByLabelText('Phone preview')).getByText('Weekend glow')).toBeInTheDocument()
  })

  it('send now saves the draft and confirms the exact phone count', async () => {
    const user = userEvent.setup()
    render(<PushNotificationsPanel />)

    await user.click(await screen.findByRole('button', { name: 'New notification' }))
    await user.type(screen.getByPlaceholderText(/Flash sale: 30% off/), 'Flash sale')
    await user.type(screen.getByPlaceholderText(/Only today/), '30% off facials today.')
    expect(await screen.findByText(/Reaches/)).toHaveTextContent('11 phones')

    await user.click(screen.getByRole('button', { name: 'Send now' }))
    await user.click(await screen.findByRole('button', { name: 'Send to 11 phones' }))

    await waitFor(() => expect(push.sendPushNow).toHaveBeenCalledWith('push-1', 11))
    expect(push.createPushNotification).toHaveBeenCalledWith(expect.objectContaining({
      title: 'Flash sale',
      message: '30% off facials today.',
      topic: 'NewOffer',
      audienceKind: 'AllOptedIn',
      linkTarget: 'Offers',
    }))
  })

  it('sends a test only to the number given', async () => {
    const user = userEvent.setup()
    render(<PushNotificationsPanel />)

    await user.click(await screen.findByRole('button', { name: 'New notification' }))
    await user.type(screen.getByPlaceholderText(/Flash sale: 30% off/), 'Test me')
    await user.type(screen.getByLabelText('Test mobile number'), '+971501234567')
    await user.click(screen.getByRole('button', { name: 'Send test' }))

    expect(await screen.findByText('Test sent to 1 phone.')).toBeInTheDocument()
    expect(push.sendTestPush).toHaveBeenCalledWith('push-1', '+971501234567')
    expect(push.sendPushNow).not.toHaveBeenCalled()
  })

  it('a sent notification is read-only and lists failed deliveries', async () => {
    const user = userEvent.setup()
    vi.mocked(push.listPushNotifications).mockResolvedValue([summary()])
    vi.mocked(push.getPushNotification).mockResolvedValue(notification({
      status: 'PartiallyFailed',
      canEdit: false,
      stats: { ...stats, targeted: 12, submitted: 10, failed: 2, opened: 4 },
    }))
    vi.mocked(push.listPushDeliveries).mockImplementation((_id, status) => Promise.resolve(status === 'Failed'
      ? [{ id: 'd1', customerName: 'Sara H', platform: 'Ios', status: 'Failed', isTest: false, errorCode: 'DeviceNotRegistered', errorMessage: null, submittedAt: null, openedAt: null }]
      : []))
    render(<PushNotificationsPanel />)

    await user.click(await screen.findByRole('button', { name: 'Flash sale' }))
    const figures = await screen.findByLabelText('Delivery figures')
    expect(figures).toHaveTextContent('Targeted phones12')
    expect(figures).toHaveTextContent('Opened4')
    expect(screen.queryByRole('button', { name: 'Send now' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Failed' }))
    expect(await screen.findByText('Sara H')).toBeInTheDocument()
    expect(screen.getByText(/DeviceNotRegistered/)).toBeInTheDocument()
  })

  it('opens a prefilled announcement when asked to', async () => {
    render(<PushNotificationsPanel initialPrefill={{ title: 'December Glow', linkTarget: 'Offers' }} />)

    expect(await screen.findByDisplayValue('December Glow')).toBeInTheDocument()
  })
})
