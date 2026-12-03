/** Local yyyy-mm-dd for a date, the format the API takes. */
export function isoDay(date: Date): string {
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const day = String(date.getDate()).padStart(2, '0')
  return `${date.getFullYear()}-${month}-${day}`
}

/** Today and the six days before it, newest first, with the label each chip shows. */
export function lastSevenDays(today: Date): { iso: string; label: string }[] {
  return Array.from({ length: 7 }, (_, index) => {
    const day = new Date(today.getFullYear(), today.getMonth(), today.getDate() - index)
    const label =
      index === 0
        ? 'Today'
        : index === 1
          ? 'Yesterday'
          : day.toLocaleDateString(undefined, { weekday: 'short', day: 'numeric' })
    return { iso: isoDay(day), label }
  })
}
