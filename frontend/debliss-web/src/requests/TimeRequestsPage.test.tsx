import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { getService } from '../api/catalogue.ts'
import { ApiError } from '../api/client.ts'
import type { Service } from '../api/contracts.ts'
import { acceptTimeRequest, declineTimeRequest, listTimeRequests } from '../api/timeRequests.ts'
import type { TimeRequest } from '../api/timeRequests.ts'
import { TimeRequestsPage } from './TimeRequestsPage.tsx'

vi.mock('../api/timeRequests.ts', () => ({
  listTimeRequests: vi.fn(),
  acceptTimeRequest: vi.fn(),
  declineTimeRequest: vi.fn(),
  announceTimeRequestsChanged: vi.fn(),
}))

vi.mock('../api/catalogue.ts', () => ({
  getService: vi.fn(),
}))

function timeRequest(overrides: Partial<TimeRequest> = {}): TimeRequest {
  return {
    id: 'tr1',
    customerId: 'c1',
    customerName: 'Lina Mansour',
    customerPhone: '+971501112222',
    serviceId: 's1',
    serviceName: 'Signature Cut',
    durationMinutes: 60,
    requestedStartsAt: '2030-10-04T07:00:00Z',
    note: 'After 11 is fine',
    status: 'Pending',
    createdAt: '2030-10-03T07:00:00Z',
    expiresAt: '2030-10-04T05:00:00Z',
    respondedAt: null,
    replyMessage: null,
    appointmentId: null,
    ...overrides,
  }
}

const service = {
  id: 's1',
  name: 'Signature Cut',
  eligibleStaff: [
    { staffId: 'st1', firstName: 'Sara', lastName: 'Stylist', jobTitle: null, isActive: true },
    { staffId: 'st2', firstName: 'Gone', lastName: 'Away', jobTitle: null, isActive: false },
  ],
} as unknown as Service

describe('TimeRequestsPage', () => {
  beforeEach(() => {
    vi.mocked(listTimeRequests).mockReset().mockResolvedValue([timeRequest()])
    vi.mocked(getService).mockReset().mockResolvedValue(service)
    vi.mocked(acceptTimeRequest).mockReset()
    vi.mocked(declineTimeRequest).mockReset()
  })

  it('lists waiting requests with the customer, service and note', async () => {
    render(<TimeRequestsPage />)

    const row = (await screen.findByText('Lina Mansour')).closest('tr')!
    expect(within(row).getByText('Signature Cut')).toBeInTheDocument()
    expect(within(row).getByText('After 11 is fine')).toBeInTheDocument()
    expect(within(row).getByText('Waiting')).toBeInTheDocument()
    expect(listTimeRequests).toHaveBeenCalledWith(true)
  })

  it('books with the chosen staff member, offering to fit in anyway when they are busy', async () => {
    const user = userEvent.setup()
    vi.mocked(acceptTimeRequest)
      .mockRejectedValueOnce(new ApiError(409, { detail: 'Sara Stylist is not available at the selected time.' }))
      .mockResolvedValueOnce(timeRequest({ status: 'Accepted' }))

    render(<TimeRequestsPage />)
    await user.click(await screen.findByRole('button', { name: 'Accept' }))

    const dialog = await screen.findByRole('dialog', { name: 'Book Lina Mansour' })
    const select = within(dialog).getByRole('combobox')
    await waitFor(() => expect(within(dialog).getByRole('option', { name: 'Sara Stylist' })).toBeInTheDocument())
    expect(within(dialog).queryByRole('option', { name: 'Gone Away' })).not.toBeInTheDocument()

    await user.selectOptions(select, 'st1')
    await user.click(within(dialog).getByRole('button', { name: 'Book it' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('not available')
    expect(acceptTimeRequest).toHaveBeenLastCalledWith('tr1', { staffId: 'st1', startsAt: null, fitInAnyway: false })

    await user.click(within(dialog).getByRole('button', { name: 'Fit in anyway' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(acceptTimeRequest).toHaveBeenLastCalledWith('tr1', { staffId: 'st1', startsAt: null, fitInAnyway: true })
  })

  it('declines with an optional message', async () => {
    const user = userEvent.setup()
    vi.mocked(declineTimeRequest).mockResolvedValue(timeRequest({ status: 'Declined' }))

    render(<TimeRequestsPage />)
    await user.click(await screen.findByRole('button', { name: 'Decline' }))

    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByRole('textbox'), '3 PM is free')
    await user.click(within(dialog).getByRole('button', { name: 'Decline' }))

    await waitFor(() => expect(declineTimeRequest).toHaveBeenCalledWith('tr1', '3 PM is free'))
  })

  it('shows answered requests without actions when asked', async () => {
    const user = userEvent.setup()
    render(<TimeRequestsPage />)
    await screen.findByText('Lina Mansour')

    vi.mocked(listTimeRequests).mockResolvedValue([timeRequest({ status: 'Declined', replyMessage: 'Fully booked' })])
    await user.click(screen.getByRole('checkbox', { name: 'Show answered' }))

    expect(await screen.findByText('“Fully booked”')).toBeInTheDocument()
    expect(listTimeRequests).toHaveBeenLastCalledWith(false)
    expect(screen.queryByRole('button', { name: 'Accept' })).not.toBeInTheDocument()
  })
})
