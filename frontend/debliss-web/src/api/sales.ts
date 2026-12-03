import { request } from './client.ts'

/** One cash expense paid from the drawer. */
export interface Expense {
  id: string
  name: string
  amount: number
  /** Salon-local day, yyyy-mm-dd. */
  expenseDate: string
  createdByName: string | null
  createdAt: string
  /** Whether the signed-in user may still change or remove it. */
  canEdit: boolean
}

export interface SaveExpenseRequest {
  name: string
  amount: number | null
}

/** A visit or bill not yet paid in full. */
export interface UnpaidBill {
  /** "NotBilled" for a completed visit with no bill yet, otherwise the bill's status. */
  kind: 'NotBilled' | 'Draft' | 'Issued' | 'PartiallyPaid' | string
  invoiceId: string | null
  invoiceNumber: string | null
  appointmentId: string | null
  clientName: string
  description: string
  amountDue: number
}

/** One salon day's money at the front desk. */
export interface SalesSummary {
  date: string
  isToday: boolean
  /** Earliest day this user may open; null for the owner (no limit). */
  earliestDate: string | null
  cash: number
  card: number
  bankTransfer: number
  other: number
  collected: number
  tips: number
  paidInvoiceCount: number
  unpaidTotal: number
  unpaid: UnpaidBill[]
  expensesTotal: number
  expenses: Expense[]
  /** Cash taken minus expenses: what the drawer should hold from the day's trade. */
  cashInDrawer: number
}

/** The day's sales sheet; today when no date is given. */
export function getSalesSummary(date?: string): Promise<SalesSummary> {
  return request('GET', date === undefined ? '/dashboard/sales-summary' : `/dashboard/sales-summary?date=${date}`)
}

export function getExpenses(date?: string): Promise<Expense[]> {
  return request('GET', date === undefined ? '/expenses' : `/expenses?date=${date}`)
}

export function createExpense(body: SaveExpenseRequest): Promise<Expense> {
  return request('POST', '/expenses', body)
}

export function updateExpense(id: string, body: SaveExpenseRequest): Promise<Expense> {
  return request('PUT', `/expenses/${id}`, body)
}

export function deleteExpense(id: string): Promise<void> {
  return request('DELETE', `/expenses/${id}`)
}
