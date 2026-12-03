import { useState } from 'react'
import { getExpenses } from '../api/sales.ts'
import { ErrorState } from '../components/ErrorState.tsx'
import { LoadingState } from '../components/LoadingState.tsx'
import { ExpensesCard } from '../dashboard/ExpensesCard.tsx'
import { isoDay, lastSevenDays } from '../dashboard/salesDays.ts'
import { formatDate } from '../format.ts'
import { useAsync } from '../useAsync.ts'

/**
 * Cash paid out of the drawer, one day at a time. Reception adds today's and
 * looks back seven days; the owner can open any day.
 */
export function ExpensesPage({ isOwner }: { isOwner: boolean }) {
  const [now] = useState(() => new Date())
  const today = isoDay(now)
  const [day, setDay] = useState(today)
  const [revision, setRevision] = useState(0)
  const expenses = useAsync(() => getExpenses(day), [day, revision])
  const total = (expenses.data ?? []).reduce((sum, expense) => sum + expense.amount, 0)

  return (
    <section className="panel expenses-page" aria-label="Expenses">
      <div className="panel-header">
        <div>
          <h2>Expenses</h2>
          <p className="row-subtext">
            Cash paid out of the drawer. It comes off the day&rsquo;s cash in the sales summary.
          </p>
        </div>
      </div>

      <div className="sales-days" role="group" aria-label="Choose a day">
        {lastSevenDays(now).map(option => (
          <button
            key={option.iso}
            type="button"
            className={option.iso === day ? 'sales-day is-active' : 'sales-day'}
            aria-pressed={option.iso === day}
            onClick={() => setDay(option.iso)}
          >
            {option.label}
          </button>
        ))}
        {isOwner && (
          <input
            type="date"
            className="sales-day-picker"
            aria-label="Pick any day"
            value={day}
            max={today}
            onChange={event => {
              if (event.target.value !== '') {
                setDay(event.target.value)
              }
            }}
          />
        )}
      </div>

      {day !== today && <p className="row-subtext">Showing {formatDate(day)}.</p>}
      {expenses.failure !== undefined && <ErrorState message={expenses.failure} onRetry={expenses.reload} />}
      {expenses.data === undefined && expenses.failure === undefined && <LoadingState label="Loading expenses…" />}
      {expenses.data !== undefined && (
        <ExpensesCard
          expenses={expenses.data}
          total={total}
          canAdd={day === today}
          onChanged={() => setRevision(value => value + 1)}
        />
      )}
    </section>
  )
}
