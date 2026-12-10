import { request, toQueryString } from './client.ts'

/**
 * Marketing & campaign management (owner). Mirrors the API's
 * Marketing contracts; enums travel as strings and the server is the only
 * authority on validity, status and slot counts.
 */

export type CampaignType = 'Flash' | 'Monthly' | 'Seasonal'
export type CampaignTheme = 'Signature' | 'Noir' | 'Festive'
export type CampaignStatus = 'Draft' | 'Scheduled' | 'Active' | 'Paused' | 'Expired' | 'Archived'
export type CampaignPublishState = 'Draft' | 'Published' | 'Paused' | 'Archived'
export type OfferSection = 'Flash' | 'Monthly'
export type OfferAvailabilityMode = 'Automatic' | 'Manual'
export type OfferState = 'Available' | 'SoldOut' | 'Expired' | 'Paused' | 'Upcoming' | 'Draft'

export const CAMPAIGN_TYPES: CampaignType[] = ['Flash', 'Monthly', 'Seasonal']
export const CAMPAIGN_THEMES: { value: CampaignTheme; label: string; hint: string }[] = [
  { value: 'Signature', label: 'Signature', hint: 'Ivory and burgundy — the everyday De Bliss look.' },
  { value: 'Noir', label: 'Noir', hint: 'Deep charcoal with gold accents, for evening and luxury drops.' },
  { value: 'Festive', label: 'Festive', hint: 'Warm blush and gold, for seasonal and holiday campaigns.' },
]
export const WEEKDAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'] as const

export const OFFER_STATE_LABELS: Record<OfferState, string> = {
  Available: 'Available',
  SoldOut: 'Sold out',
  Expired: 'Expired',
  Paused: 'Paused',
  Upcoming: 'Upcoming',
  Draft: 'Draft',
}

export interface CampaignSummary {
  id: string
  name: string
  type: CampaignType
  status: CampaignStatus
  theme: CampaignTheme
  startsAt: string
  endsAt: string
  displayOrder: number
  flashOfferCount: number
  monthlyOfferCount: number
  bookedCount: number
}

export interface ReservedSlot {
  id: string
  startsAt: string
  staffId: string | null
  staffName: string | null
}

export interface CampaignOffer {
  id: string
  campaignId: string
  section: OfferSection
  serviceId: string
  serviceName: string
  durationMinutes: number
  servicePrice: number
  title: string
  description: string | null
  imageUrl: string | null
  originalPrice: number | null
  promoPrice: number
  discountPercent: number | null
  validFrom: string | null
  validUntil: string | null
  bookingClosesAt: string | null
  totalSlots: number | null
  maxBookingsPerDay: number | null
  eligibleDays: string[]
  windowStart: string | null
  windowEnd: string | null
  minimumNoticeMinutes: number
  availabilityMode: OfferAvailabilityMode
  terms: string | null
  displayOrder: number
  isPaused: boolean
  staffIds: string[]
  dates: string[]
  reservedSlots: ReservedSlot[]
  bookedCount: number
  remainingSlots: number | null
  state: OfferState
}

export interface Campaign {
  id: string
  name: string
  type: CampaignType
  description: string | null
  bannerImageUrl: string | null
  startsAt: string
  endsAt: string
  publishState: CampaignPublishState
  status: CampaignStatus
  theme: CampaignTheme
  showFlashSection: boolean
  showMonthlySection: boolean
  displayOrder: number
  publishedAt: string | null
  createdAt: string
  updatedAt: string | null
  offers: CampaignOffer[]
}

export interface SaveCampaignRequest {
  name: string
  type: CampaignType
  description: string | null
  bannerImageUrl: string | null
  startsAt: string | null
  endsAt: string | null
  theme: CampaignTheme
  showFlashSection: boolean
  showMonthlySection: boolean
  displayOrder: number
}

export interface SaveOfferRequest {
  section: OfferSection
  serviceId: string | null
  title: string
  description: string | null
  imageUrl: string | null
  originalPrice: number | null
  promoPrice: number | null
  validFrom: string | null
  validUntil: string | null
  bookingClosesAt: string | null
  totalSlots: number | null
  maxBookingsPerDay: number | null
  eligibleDays: string[]
  windowStart: string | null
  windowEnd: string | null
  minimumNoticeMinutes: number
  availabilityMode: OfferAvailabilityMode
  terms: string | null
  displayOrder: number
  isPaused: boolean
  staffIds: string[]
  dates: string[]
  reservedSlots: { startsAt: string; staffId: string | null }[]
}

export interface PublicOffer {
  id: string
  section: OfferSection
  title: string
  description: string | null
  imageUrl: string | null
  serviceId: string
  serviceName: string
  categoryName: string | null
  durationMinutes: number
  originalPrice: number | null
  promoPrice: number
  discountPercent: number | null
  validFrom: string
  validUntil: string
  bookingClosesAt: string | null
  totalSlots: number | null
  bookedSlots: number
  remainingSlots: number | null
  eligibleDays: string[]
  windowStart: string | null
  windowEnd: string | null
  dates: string[]
  terms: string | null
  state: OfferState
  isBookable: boolean
}

export interface CampaignPreview {
  id: string
  name: string
  type: CampaignType
  description: string | null
  bannerImageUrl: string | null
  theme: CampaignTheme
  status: CampaignStatus
  startsAt: string
  endsAt: string
  showFlashSection: boolean
  showMonthlySection: boolean
  flashOffers: PublicOffer[]
  monthlyOffers: PublicOffer[]
}

export interface OfferReportRow {
  offerId: string
  campaignId: string
  campaignName: string
  campaignStatus: CampaignStatus
  offerTitle: string
  section: OfferSection
  state: OfferState
  promoPrice: number
  totalSlots: number | null
  booked: number
  remaining: number | null
  completed: number
  cancelled: number
  bookedRevenue: number
  completedRevenue: number
}

export interface CampaignReport {
  totalBookings: number
  totalBookedRevenue: number
  totalCompletedRevenue: number
  offers: OfferReportRow[]
}

export function listCampaigns(): Promise<CampaignSummary[]> {
  return request('GET', '/campaigns')
}

export function getCampaign(id: string): Promise<Campaign> {
  return request('GET', `/campaigns/${id}`)
}

export function createCampaign(body: SaveCampaignRequest): Promise<Campaign> {
  return request('POST', '/campaigns', body)
}

export function updateCampaign(id: string, body: SaveCampaignRequest): Promise<Campaign> {
  return request('PUT', `/campaigns/${id}`, body)
}

export type CampaignAction = 'publish' | 'pause' | 'resume' | 'unpublish' | 'archive'

export function runCampaignAction(id: string, action: CampaignAction): Promise<Campaign> {
  return request('POST', `/campaigns/${id}/${action}`)
}

export function previewCampaign(id: string): Promise<CampaignPreview> {
  return request('GET', `/campaigns/${id}/preview`)
}

export function addOffer(campaignId: string, body: SaveOfferRequest): Promise<Campaign> {
  return request('POST', `/campaigns/${campaignId}/offers`, body)
}

export function updateOffer(campaignId: string, offerId: string, body: SaveOfferRequest): Promise<Campaign> {
  return request('PUT', `/campaigns/${campaignId}/offers/${offerId}`, body)
}

export function removeOffer(campaignId: string, offerId: string): Promise<Campaign> {
  return request('DELETE', `/campaigns/${campaignId}/offers/${offerId}`)
}

export function getCampaignReport(campaignId?: string): Promise<CampaignReport> {
  return request('GET', `/campaigns/report${toQueryString({ campaignId })}`)
}

/** ISO instant → the value a datetime-local input shows, in the browser's zone (the salon's own PC). */
export function toLocalInput(iso: string | null): string {
  if (iso === null) {
    return ''
  }

  const date = new Date(iso)
  const pad = (value: number) => String(value).padStart(2, '0')

  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

/** datetime-local value → ISO instant, or null when blank. */
export function fromLocalInput(value: string): string | null {
  return value.trim() === '' ? null : new Date(value).toISOString()
}
