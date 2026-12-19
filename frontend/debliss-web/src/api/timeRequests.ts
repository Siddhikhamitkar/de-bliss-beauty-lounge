import { request } from './client.ts'

export type TimeRequestStatus = 'Pending' | 'Accepted' | 'Declined' | 'Expired' | 'Cancelled'

/** A customer's "can you fit me in?" request, as reception sees it. */
export interface TimeRequest {
  id: string
  customerId: string
  customerName: string
  customerPhone: string | null
  serviceId: string
  serviceName: string
  durationMinutes: number
  requestedStartsAt: string
  note: string | null
  status: TimeRequestStatus
  createdAt: string
  expiresAt: string
  respondedAt: string | null
  replyMessage: string | null
  appointmentId: string | null
}

export interface AcceptTimeRequestBody {
  staffId: string | null
  /** Null keeps the time the customer asked for. */
  startsAt: string | null
  /** Book even though the staff member's calendar shows them busy. */
  fitInAnyway: boolean
}

export function listTimeRequests(openOnly: boolean): Promise<TimeRequest[]> {
  return request('GET', `/time-requests?openOnly=${openOnly}`)
}

export async function countOpenTimeRequests(): Promise<number> {
  const result = await request<{ open: number }>('GET', '/time-requests/open-count')
  return result.open
}

export function acceptTimeRequest(id: string, body: AcceptTimeRequestBody): Promise<TimeRequest> {
  return request('POST', `/time-requests/${id}/accept`, body)
}

export function declineTimeRequest(id: string, message: string | null): Promise<TimeRequest> {
  return request('POST', `/time-requests/${id}/decline`, { message })
}

/** Fired after a request is answered, so the sidebar badge recounts at once. */
export const TIME_REQUESTS_CHANGED = 'debliss:time-requests-changed'

export function announceTimeRequestsChanged(): void {
  window.dispatchEvent(new Event(TIME_REQUESTS_CHANGED))
}
