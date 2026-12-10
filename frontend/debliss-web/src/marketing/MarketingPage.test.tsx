import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { getService, searchIndividualServices } from '../api/catalogue.ts'
import { ApiError } from '../api/client.ts'
import type { Service, ServiceSummary } from '../api/contracts.ts'
import {
  addOffer,
  createCampaign,
  getCampaign,
  getCampaignReport,
  listCampaigns,
  previewCampaign,
  runCampaignAction,
} from '../api/marketing.ts'
import type { Campaign, CampaignOffer, CampaignSummary } from '../api/marketing.ts'
import { MarketingPage } from './MarketingPage.tsx'

vi.mock('../api/marketing.ts', async importOriginal => {
  const actual = await importOriginal<typeof import('../api/marketing.ts')>()

  return {
    ...actual,
    listCampaigns: vi.fn(),
    getCampaign: vi.fn(),
    createCampaign: vi.fn(),
    updateCampaign: vi.fn(),
    runCampaignAction: vi.fn(),
    previewCampaign: vi.fn(),
    addOffer: vi.fn(),
    updateOffer: vi.fn(),
    removeOffer: vi.fn(),
    getCampaignReport: vi.fn(),
  }
})

vi.mock('../api/catalogue.ts', () => ({
  searchIndividualServices: vi.fn(),
  getService: vi.fn(),
}))

const blowout: ServiceSummary = {
  id: 'svc1',
  name: 'Brazilian Blowout',
  categoryId: 'cat1',
  categoryName: 'Hair',
  durationMinutes: 120,
  price: 650,
  isActive: true,
  isOnlineBookable: true,
} as ServiceSummary

function summary(overrides: Partial<CampaignSummary> = {}): CampaignSummary {
  return {
    id: 'c1',
    name: 'December Glow',
    type: 'Flash',
    status: 'Draft',
    theme: 'Signature',
    startsAt: '2026-12-01T06:00:00Z',
    endsAt: '2026-12-31T19:00:00Z',
    displayOrder: 0,
    flashOfferCount: 1,
    monthlyOfferCount: 0,
    bookedCount: 3,
    ...overrides,
  }
}

function offer(overrides: Partial<CampaignOffer> = {}): CampaignOffer {
  return {
    id: 'o1',
    campaignId: 'c1',
    section: 'Flash',
    serviceId: 'svc1',
    serviceName: 'Brazilian Blowout',
    durationMinutes: 120,
    servicePrice: 650,
    title: 'Blowout Flash',
    description: null,
    imageUrl: null,
    originalPrice: 650,
    promoPrice: 449,
    discountPercent: 31,
    validFrom: null,
    validUntil: null,
    bookingClosesAt: null,
    totalSlots: 20,
    maxBookingsPerDay: null,
    eligibleDays: ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'],
    windowStart: '10:00',
    windowEnd: '17:00',
    minimumNoticeMinutes: 120,
    availabilityMode: 'Automatic',
    terms: null,
    displayOrder: 0,
    isPaused: false,
    staffIds: [],
    dates: [],
    reservedSlots: [],
    bookedCount: 3,
    remainingSlots: 17,
    state: 'Available',
    ...overrides,
  }
}

function campaign(overrides: Partial<Campaign> = {}): Campaign {
  return {
    id: 'c1',
    name: 'December Glow',
    type: 'Flash',
    description: null,
    bannerImageUrl: null,
    startsAt: '2026-12-01T06:00:00Z',
    endsAt: '2026-12-31T19:00:00Z',
    publishState: 'Draft',
    status: 'Draft',
    theme: 'Signature',
    showFlashSection: true,
    showMonthlySection: true,
    displayOrder: 0,
    publishedAt: null,
    createdAt: '2026-11-20T06:00:00Z',
    updatedAt: null,
    offers: [offer()],
    ...overrides,
  }
}

describe('MarketingPage', () => {
  beforeEach(() => {
    vi.mocked(listCampaigns).mockResolvedValue([summary()])
    vi.mocked(getCampaign).mockResolvedValue(campaign())
    vi.mocked(searchIndividualServices).mockResolvedValue({
      items: [blowout],
      totalCount: 1,
      page: 1,
      pageSize: 200,
      totalPages: 1,
      hasPreviousPage: false,
      hasNextPage: false,
    })
    vi.mocked(getService).mockResolvedValue({
      eligibleStaff: [{ staffId: 'st1', firstName: 'Sara', lastName: 'Stylist', jobTitle: null, isActive: true }],
    } as unknown as Service)
    vi.mocked(getCampaignReport).mockResolvedValue({ totalBookings: 0, totalBookedRevenue: 0, totalCompletedRevenue: 0, offers: [] })
  })

  it('lists campaigns with their status and opens one with its flash offers and slots', async () => {
    const user = userEvent.setup()
    render(<MarketingPage />)

    expect(await screen.findByRole('button', { name: 'December Glow' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'December Glow' }))

    expect(await screen.findByRole('heading', { name: /December Glow/ })).toBeInTheDocument()
    const row = screen.getByRole('row', { name: /Blowout Flash/ })
    expect(within(row).getByText('3 / 20')).toBeInTheDocument()
    expect(within(row).getByText('Available')).toBeInTheDocument()
    expect(screen.getByText('No monthly offers.')).toBeInTheDocument()
  })

  it('publishes a draft and shows the new status', async () => {
    vi.mocked(runCampaignAction).mockResolvedValue(campaign({ publishState: 'Published', status: 'Active' }))
    const user = userEvent.setup()
    render(<MarketingPage />)

    await user.click(await screen.findByRole('button', { name: 'December Glow' }))
    await user.click(await screen.findByRole('button', { name: /^(Publish|Schedule)$/ }))

    expect(runCampaignAction).toHaveBeenCalledWith('c1', 'publish')
    expect(await screen.findByRole('button', { name: 'Pause' })).toBeInTheDocument()
  })

  it('shows the server refusal when another campaign overlaps', async () => {
    vi.mocked(runCampaignAction).mockRejectedValue(
      new ApiError(409, { title: 'Conflict', detail: "'November' is already published for part of these dates." }),
    )
    const user = userEvent.setup()
    render(<MarketingPage />)

    await user.click(await screen.findByRole('button', { name: 'December Glow' }))
    await user.click(await screen.findByRole('button', { name: /^(Publish|Schedule)$/ }))

    expect(await screen.findByRole('alert')).toHaveTextContent('already published')
  })

  it('adds a flash offer with its days, hours and price', async () => {
    vi.mocked(getCampaign).mockResolvedValue(campaign({ offers: [] }))
    vi.mocked(addOffer).mockResolvedValue(campaign())
    const user = userEvent.setup()
    render(<MarketingPage />)

    await user.click(await screen.findByRole('button', { name: 'December Glow' }))
    await user.click(await screen.findByRole('button', { name: 'Add flash offer' }))

    const form = await screen.findByRole('form', { name: 'Offer details' })
    await user.selectOptions(within(form).getByRole('combobox', { name: 'Service' }), 'svc1')
    await user.type(within(form).getByRole('spinbutton', { name: /Offer price/ }), '449')
    expect(within(form).getByText(/31% off/)).toBeInTheDocument()
    await user.click(within(form).getByRole('button', { name: 'Add offer' }))

    await waitFor(() => expect(addOffer).toHaveBeenCalled())
    const [campaignId, body] = vi.mocked(addOffer).mock.calls[0]
    expect(campaignId).toBe('c1')
    expect(body).toMatchObject({
      section: 'Flash',
      serviceId: 'svc1',
      title: 'Brazilian Blowout',
      originalPrice: 650,
      promoPrice: 449,
      totalSlots: 20,
      eligibleDays: ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'],
      windowStart: '10:00',
      windowEnd: '17:00',
      minimumNoticeMinutes: 120,
      availabilityMode: 'Automatic',
    })
  })

  it('previews the campaign as customers will see it', async () => {
    vi.mocked(previewCampaign).mockResolvedValue({
      id: 'c1',
      name: 'December Glow',
      type: 'Flash',
      description: 'Treat yourself.',
      bannerImageUrl: null,
      theme: 'Noir',
      status: 'Draft',
      startsAt: '2026-12-01T06:00:00Z',
      endsAt: '2026-12-31T19:00:00Z',
      showFlashSection: true,
      showMonthlySection: true,
      flashOffers: [{
        id: 'o1', section: 'Flash', title: 'Blowout Flash', description: null, imageUrl: null, serviceId: 'svc1',
        serviceName: 'Brazilian Blowout', categoryName: 'Hair', durationMinutes: 120, originalPrice: 650, promoPrice: 449,
        discountPercent: 31, validFrom: '2026-12-01T06:00:00Z', validUntil: '2026-12-31T19:00:00Z', bookingClosesAt: null,
        totalSlots: 20, bookedSlots: 20, remainingSlots: 0, eligibleDays: ['Monday'], windowStart: '10:00', windowEnd: '17:00',
        dates: [], terms: null, state: 'SoldOut', isBookable: false,
      }],
      monthlyOffers: [],
    })
    const user = userEvent.setup()
    render(<MarketingPage />)

    await user.click(await screen.findByRole('button', { name: 'December Glow' }))
    await user.click(await screen.findByRole('button', { name: 'Preview' }))

    const drawer = await screen.findByRole('dialog', { name: 'Customer preview' })
    expect(await within(drawer).findByText('Limited-time offers')).toBeInTheDocument()
    expect(within(drawer).getByText('-31%')).toBeInTheDocument()
    expect(within(drawer).getByRole('button', { name: 'Sold out' })).toBeDisabled()
    expect(within(drawer).getByText(/Customers will only see this while it is Active/)).toBeInTheDocument()
  })

  it('creates a campaign and opens it', async () => {
    vi.mocked(createCampaign).mockResolvedValue(campaign({ id: 'c2', name: 'January Calm', offers: [] }))
    vi.mocked(getCampaign).mockResolvedValue(campaign({ id: 'c2', name: 'January Calm', offers: [] }))
    const user = userEvent.setup()
    render(<MarketingPage />)

    await user.click(await screen.findByRole('button', { name: 'New campaign' }))
    await user.type(screen.getByRole('textbox', { name: 'Campaign name' }), 'January Calm')
    await user.click(screen.getByRole('button', { name: 'Create campaign' }))

    expect(createCampaign).toHaveBeenCalledWith(expect.objectContaining({ name: 'January Calm', type: 'Monthly', theme: 'Signature' }))
    expect(await screen.findByRole('heading', { name: /January Calm/ })).toBeInTheDocument()
  })
})
