import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { SalesSummaryPanel } from './SalesSummaryPanel.tsx'
import type { SalesSummary } from '../api/sales.ts'
import { createExpense, deleteExpense, getSalesSummary } from '../api/sales.ts'

vi.mock('../api/sales.ts', () => ({
  getSalesSummary: vi.fn(),
  getExpenses: vi.fn(),
  createExpense: vi.fn(),
  updateExpense: vi.fn(),
  deleteExpense: vi.fn(),
}))

const DAY: SalesSummary = {
  date: '2026-10-03',
  isToday: true,
  earliestDate: '2026-09-27',
  cash: 500,
  card: 860,
  bankTransfer: 100,
  other: 0,
  collected: 1460,
  tips: 45,
  paidInvoiceCount: 6,
  unpaidTotal: 400,
  unpaid: [
    { kind: 'NotBilled', invoiceId: null, invoiceNumber: null, appointmentId: 'appt-1', clientName: 'Jay Velide', description: 'Full Hair Color', amountDue: 250 },
    { kind: 'Draft', invoiceId: 'inv-7', invoiceNumber: 'INV-7', appointmentId: 'appt-2', clientName: 'Siddhi K', description: 'Facial', amountDue: 150 },
  ],
  expensesTotal: 50,
  expenses: [
    { id: 'e1', name: 'Milk and tea', amount: 12, expenseDate: '2026-10-03', createdByName: 'Front Desk', createdAt: '2026-10-03T09:00:00Z', canEdit: true },
    { id: 'e2', name: 'Taxi', amount: 38, expenseDate: '2026-10-03', createdByName: null, createdAt: '2026-10-03T10:00:00Z', canEdit: true },
  ],
  cashInDrawer: 450,
}

describe('SalesSummaryPanel', () => {
  beforeEach(() => {
    vi.mocked(getSalesSummary).mockReset().mockResolvedValue(DAY)
    vi.mocked(createExpense).mockReset()
    vi.mocked(deleteExpense).mockReset()
  })

  it('shows the day by method, tips, expenses and the cash the drawer should hold', async () => {
    render(<SalesSummaryPanel isOwner={false} onCheckout={vi.fn()} onOpenInvoice={vi.fn()} />)

    expect(await screen.findByText('AED 500.00')).toBeInTheDocument()
    expect(screen.getByText('AED 860.00')).toBeInTheDocument()
    expect(screen.getByText('AED 45.00')).toBeInTheDocument()
    expect(screen.getByText('−AED 50.00', { selector: '.sales-tile-value' })).toBeInTheDocument()
    expect(screen.getByText('AED 450.00')).toBeInTheDocument()
    expect(screen.getByText('AED 1,460.00 collected from 6 paid bills')).toBeInTheDocument()
  })

  it('lists who still owes and opens the right checkout for each', async () => {
    const onCheckout = vi.fn()
    const onOpenInvoice = vi.fn()
    const user = userEvent.setup()
    render(<SalesSummaryPanel isOwner={false} onCheckout={onCheckout} onOpenInvoice={onOpenInvoice} />)

    const unpaid = await screen.findByRole('group', { name: 'Unpaid' })
    expect(within(unpaid).getByText('Not checked out · Full Hair Color')).toBeInTheDocument()

    const [jay, siddhi] = within(unpaid).getAllByRole('button', { name: 'Checkout' })
    await user.click(jay)
    await user.click(siddhi)

    expect(onCheckout).toHaveBeenCalledWith('appt-1')
    expect(onOpenInvoice).toHaveBeenCalledWith('inv-7')
  })

  it('adds an expense in one line and reloads the totals', async () => {
    vi.mocked(createExpense).mockResolvedValue(DAY.expenses[0])
    const user = userEvent.setup()
    render(<SalesSummaryPanel isOwner={false} onCheckout={vi.fn()} onOpenInvoice={vi.fn()} />)

    await user.type(await screen.findByLabelText('Expense name'), 'Flowers')
    await user.type(screen.getByLabelText('Expense amount'), '25.5')
    await user.click(screen.getByRole('button', { name: 'Add' }))

    expect(createExpense).toHaveBeenCalledWith({ name: 'Flowers', amount: 25.5 })
    await waitFor(() => expect(getSalesSummary).toHaveBeenCalledTimes(2))
    expect(screen.getByLabelText('Expense name')).toHaveValue('')
  })

  it('asks once more before removing an expense', async () => {
    vi.mocked(deleteExpense).mockResolvedValue(undefined)
    const user = userEvent.setup()
    render(<SalesSummaryPanel isOwner={false} onCheckout={vi.fn()} onOpenInvoice={vi.fn()} />)

    await user.click(await screen.findByRole('button', { name: 'Remove Taxi' }))
    expect(deleteExpense).not.toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: 'Remove' }))

    expect(deleteExpense).toHaveBeenCalledWith('e2')
  })

  it('hides the add form on an earlier day, and only the owner gets a free date picker', async () => {
    vi.mocked(getSalesSummary).mockResolvedValue({ ...DAY, isToday: false, date: '2026-10-02' })
    const { unmount } = render(<SalesSummaryPanel isOwner={false} onCheckout={vi.fn()} onOpenInvoice={vi.fn()} />)

    await screen.findByText('Taxi')
    expect(screen.queryByLabelText('Expense name')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Pick any day')).not.toBeInTheDocument()
    expect(screen.getAllByRole('button', { pressed: false }).length + 1).toBe(7)
    unmount()

    render(<SalesSummaryPanel isOwner onCheckout={vi.fn()} onOpenInvoice={vi.fn()} />)
    expect(await screen.findByLabelText('Pick any day')).toBeInTheDocument()
  })

  it('loads the chosen day when a day chip is pressed', async () => {
    const user = userEvent.setup()
    render(<SalesSummaryPanel isOwner={false} onCheckout={vi.fn()} onOpenInvoice={vi.fn()} />)
    await screen.findByText('Taxi')

    await user.click(screen.getByRole('button', { name: 'Yesterday' }))

    const yesterday = new Date()
    yesterday.setDate(yesterday.getDate() - 1)
    const iso = `${yesterday.getFullYear()}-${String(yesterday.getMonth() + 1).padStart(2, '0')}-${String(yesterday.getDate()).padStart(2, '0')}`
    await waitFor(() => expect(getSalesSummary).toHaveBeenLastCalledWith(iso))
  })
})
