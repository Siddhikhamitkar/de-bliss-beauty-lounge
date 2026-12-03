import { useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError, describeFailure } from '../api/client.ts'
import { createExpense, deleteExpense, updateExpense } from '../api/sales.ts'
import type { Expense } from '../api/sales.ts'
import { formatMoney } from '../format.ts'

interface ExpensesCardProps {
  expenses: Expense[]
  total: number
  /** New expenses always land on today, so the add form shows only then. */
  canAdd: boolean
  /** Reload whatever shows the totals after any change. */
  onChanged: () => void
}

function firstFieldError(error: unknown): string {
  if (error instanceof ApiError) {
    const first = Object.values(error.errors).flat()[0]
    if (first !== undefined) {
      return first
    }
  }
  return describeFailure(error)
}

/**
 * Cash paid out of the drawer: a name and an amount, added in one line.
 * Reception can fix today's entries; earlier days are read-only for them.
 */
export function ExpensesCard({ expenses, total, canAdd, onChanged }: ExpensesCardProps) {
  const [name, setName] = useState('')
  const [amount, setAmount] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string>()
  const [editingId, setEditingId] = useState<string | null>(null)
  const [editName, setEditName] = useState('')
  const [editAmount, setEditAmount] = useState('')
  const [confirmingId, setConfirmingId] = useState<string | null>(null)

  async function run(action: () => Promise<unknown>, after?: () => void) {
    setBusy(true)
    setFailure(undefined)
    try {
      await action()
      after?.()
      onChanged()
    } catch (error: unknown) {
      setFailure(firstFieldError(error))
    } finally {
      setBusy(false)
    }
  }

  function add(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    void run(
      () => createExpense({ name: name.trim(), amount: amount.trim() === '' ? null : Number(amount) }),
      () => {
        setName('')
        setAmount('')
      },
    )
  }

  function saveEdit(id: string) {
    void run(
      () => updateExpense(id, { name: editName.trim(), amount: editAmount.trim() === '' ? null : Number(editAmount) }),
      () => setEditingId(null),
    )
  }

  return (
    <div className="sales-block" aria-label="Expenses" role="group">
      <div className="sales-block-head">
        <h3>Expenses</h3>
        <span className="sales-block-total">−{formatMoney('AED', total)}</span>
      </div>

      {canAdd && (
        <form className="expense-add" onSubmit={add} noValidate>
          <input
            aria-label="Expense name"
            placeholder="What was it for? e.g. Milk, taxi"
            value={name}
            maxLength={200}
            disabled={busy}
            onChange={event => setName(event.target.value)}
          />
          <input
            aria-label="Expense amount"
            type="number"
            min="0.01"
            step="0.01"
            placeholder="AED"
            value={amount}
            disabled={busy}
            onChange={event => setAmount(event.target.value)}
          />
          <button type="submit" className="button button-primary" disabled={busy}>
            Add
          </button>
        </form>
      )}

      {failure !== undefined && <p className="banner" role="alert">{failure}</p>}

      {expenses.length === 0 ? (
        <p className="sales-empty">No expenses recorded.</p>
      ) : (
        <ul className="sales-list">
          {expenses.map(expense =>
            editingId === expense.id ? (
              <li key={expense.id} className="sales-list-row is-editing">
                <input
                  aria-label="Edit expense name"
                  value={editName}
                  maxLength={200}
                  disabled={busy}
                  onChange={event => setEditName(event.target.value)}
                />
                <input
                  aria-label="Edit expense amount"
                  type="number"
                  min="0.01"
                  step="0.01"
                  value={editAmount}
                  disabled={busy}
                  onChange={event => setEditAmount(event.target.value)}
                />
                <button type="button" className="button button-primary button-compact" disabled={busy} onClick={() => saveEdit(expense.id)}>
                  Save
                </button>
                <button type="button" className="button button-compact" disabled={busy} onClick={() => setEditingId(null)}>
                  Cancel
                </button>
              </li>
            ) : (
              <li key={expense.id} className="sales-list-row">
                <span className="sales-list-main">
                  <span className="sales-list-title">{expense.name}</span>
                  {expense.createdByName !== null && (
                    <span className="sales-list-sub">by {expense.createdByName}</span>
                  )}
                </span>
                <span className="sales-list-amount">{formatMoney('AED', expense.amount)}</span>
                {expense.canEdit && (
                  <span className="sales-list-actions">
                    {confirmingId === expense.id ? (
                      <>
                        <button
                          type="button"
                          className="button button-compact is-danger"
                          disabled={busy}
                          onClick={() => void run(() => deleteExpense(expense.id), () => setConfirmingId(null))}
                        >
                          Remove
                        </button>
                        <button type="button" className="button button-compact" onClick={() => setConfirmingId(null)}>
                          Keep
                        </button>
                      </>
                    ) : (
                      <>
                        <button
                          type="button"
                          className="button button-compact"
                          aria-label={`Edit ${expense.name}`}
                          disabled={busy}
                          onClick={() => {
                            setEditingId(expense.id)
                            setEditName(expense.name)
                            setEditAmount(String(expense.amount))
                          }}
                        >
                          Edit
                        </button>
                        <button
                          type="button"
                          className="button button-compact"
                          aria-label={`Remove ${expense.name}`}
                          disabled={busy}
                          onClick={() => setConfirmingId(expense.id)}
                        >
                          ×
                        </button>
                      </>
                    )}
                  </span>
                )}
              </li>
            ),
          )}
        </ul>
      )}
    </div>
  )
}
