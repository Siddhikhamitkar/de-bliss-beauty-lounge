import { request, toQueryString } from './client.ts'

/**
 * Push notifications (owner). Mirrors the API's push contracts; enums travel
 * as strings. Editing never sends: only send (with the confirmed device
 * count) and schedule queue a notification for the server's sender.
 */

export type PushTopic =
  | 'NewOffer' | 'FlashSale' | 'LimitedSlots' | 'MonthlyCampaign' | 'SeasonalCampaign'
  | 'Welcome' | 'BirthdayOffer' | 'CustomerReward' | 'ReEngagement'
export type PushCategory = 'Marketing' | 'Appointment' | 'Engagement'
export type PushAudienceKind = 'AllOptedIn' | 'BookedCategories' | 'NotVisitedFor' | 'BirthdayThisMonth' | 'NeverVisited'
export type PushLinkTarget = 'Home' | 'Offers' | 'Campaign' | 'Offer' | 'Bookings' | 'Profile'
export type PushStatus = 'Draft' | 'Scheduled' | 'Sending' | 'Sent' | 'PartiallyFailed' | 'Failed'
export type PushDeliveryStatus = 'Pending' | 'Submitting' | 'Submitted' | 'Confirmed' | 'Failed' | 'Unknown'

export const PUSH_TOPICS: { group: string; options: { value: PushTopic; label: string }[] }[] = [
  {
    group: 'Marketing (customers who allow promotions)',
    options: [
      { value: 'NewOffer', label: 'New offer' },
      { value: 'FlashSale', label: 'Flash sale' },
      { value: 'LimitedSlots', label: 'Limited slots left' },
      { value: 'MonthlyCampaign', label: 'Monthly campaign' },
      { value: 'SeasonalCampaign', label: 'Seasonal campaign' },
    ],
  },
  {
    group: 'Engagement (customers who allow updates & rewards)',
    options: [
      { value: 'Welcome', label: 'Welcome' },
      { value: 'BirthdayOffer', label: 'Birthday offer' },
      { value: 'CustomerReward', label: 'Customer reward' },
      { value: 'ReEngagement', label: 'We miss you' },
    ],
  },
]

export const TOPIC_LABELS: Record<string, string> = Object.fromEntries(
  PUSH_TOPICS.flatMap(group => group.options.map(option => [option.value, option.label])),
)

export const AUDIENCES: { value: PushAudienceKind; label: string }[] = [
  { value: 'AllOptedIn', label: 'Everyone who opted in' },
  { value: 'BookedCategories', label: 'Customers who booked chosen services' },
  { value: 'NotVisitedFor', label: 'Customers who have not visited for a while' },
  { value: 'BirthdayThisMonth', label: 'Birthdays this month' },
  { value: 'NeverVisited', label: 'Signed up but never visited' },
]

export const LINK_TARGETS: { value: PushLinkTarget; label: string }[] = [
  { value: 'Offers', label: 'Offers page' },
  { value: 'Campaign', label: 'A campaign' },
  { value: 'Offer', label: 'One offer' },
  { value: 'Home', label: 'App home' },
  { value: 'Bookings', label: 'My bookings' },
  { value: 'Profile', label: 'Profile' },
]

export const STATUS_LABELS: Record<PushStatus, string> = {
  Draft: 'Draft',
  Scheduled: 'Scheduled',
  Sending: 'Sending',
  Sent: 'Sent',
  PartiallyFailed: 'Partially failed',
  Failed: 'Failed',
}

export interface PushStats {
  targeted: number
  pending: number
  submitted: number
  confirmed: number
  failed: number
  unknown: number
  opened: number
}

export interface PushNotificationSummary {
  id: string
  title: string
  topic: PushTopic
  category: PushCategory
  status: PushStatus
  scheduledFor: string | null
  completedAt: string | null
  campaignId: string | null
  campaignName: string | null
  stats: PushStats
  createdAt: string
}

export interface PushNotification {
  id: string
  title: string
  message: string
  imageUrl: string | null
  topic: PushTopic
  category: PushCategory
  audienceKind: PushAudienceKind
  audienceCategoryIds: string[]
  audienceInactiveDays: number | null
  linkTarget: PushLinkTarget
  linkTargetId: string | null
  linkPath: string
  campaignId: string | null
  campaignName: string | null
  campaignOfferId: string | null
  campaignOfferTitle: string | null
  status: PushStatus
  scheduledFor: string | null
  sendStartedAt: string | null
  completedAt: string | null
  failureReason: string | null
  createdByName: string | null
  createdAt: string
  canEdit: boolean
  stats: PushStats
  recentCampaignSends: number
}

export interface SavePushNotificationRequest {
  title: string
  message: string
  imageUrl: string | null
  topic: PushTopic
  audienceKind: PushAudienceKind
  audienceCategoryIds: string[] | null
  audienceInactiveDays: number | null
  linkTarget: PushLinkTarget
  linkTargetId: string | null
  campaignId: string | null
  campaignOfferId: string | null
}

export interface PushAudience {
  customers: number
  devices: number
}

export interface TestPushResult {
  devices: number
  submitted: number
  failed: number
  errors: string[]
}

export interface PushDelivery {
  id: string
  customerName: string
  platform: string
  status: PushDeliveryStatus
  isTest: boolean
  errorCode: string | null
  errorMessage: string | null
  submittedAt: string | null
  openedAt: string | null
}

export function listPushNotifications(): Promise<PushNotificationSummary[]> {
  return request('GET', '/push-notifications')
}

export function getPushNotification(id: string): Promise<PushNotification> {
  return request('GET', `/push-notifications/${id}`)
}

export function createPushNotification(body: SavePushNotificationRequest): Promise<PushNotification> {
  return request('POST', '/push-notifications', body)
}

export function updatePushNotification(id: string, body: SavePushNotificationRequest): Promise<PushNotification> {
  return request('PUT', `/push-notifications/${id}`, body)
}

export function deletePushNotification(id: string): Promise<void> {
  return request('DELETE', `/push-notifications/${id}`)
}

export function previewPushAudience(body: {
  topic: PushTopic
  audienceKind: PushAudienceKind
  audienceCategoryIds: string[] | null
  audienceInactiveDays: number | null
}): Promise<PushAudience> {
  return request('POST', '/push-notifications/audience-preview', body)
}

export function sendPushNow(id: string, confirmedDevices: number): Promise<PushNotification> {
  return request('POST', `/push-notifications/${id}/send`, { confirmedDevices })
}

export function schedulePush(id: string, scheduledFor: string): Promise<PushNotification> {
  return request('POST', `/push-notifications/${id}/schedule`, { scheduledFor })
}

export function unschedulePush(id: string): Promise<PushNotification> {
  return request('POST', `/push-notifications/${id}/unschedule`)
}

export function sendTestPush(id: string, mobileNumber: string): Promise<TestPushResult> {
  return request('POST', `/push-notifications/${id}/test`, { mobileNumber })
}

export function listPushDeliveries(id: string, status?: PushDeliveryStatus): Promise<PushDelivery[]> {
  return request('GET', `/push-notifications/${id}/deliveries${toQueryString({ status })}`)
}
