// Shared chart geometry. Always include zero, preserve sign, and handle all-zero data.
export function chartRange(values: number[]) {
  const min = Math.min(0, ...values)
  const max = Math.max(0, ...values)
  const span = max - min || 1
  return { min, max, span, zero: (0 - min) / span * 100 }
}

export function barGeometry(value: number, range: ReturnType<typeof chartRange>) {
  return {
    bottom: (Math.min(0, value) - range.min) / range.span * 100,
    height: Math.abs(value) / range.span * 100,
  }
}

export function calendarMonths(from: string, to: string) {
  const [fy, fm] = from.split('-').map(Number)
  const [ty, tm] = to.split('-').map(Number)
  return (ty - fy) * 12 + tm - fm + 1
}

// Never allow catalogue text to be interpreted as a spreadsheet formula.
export function analyticsCsvCell(value: string | number | null) {
  if (value === null) return ''
  if (typeof value === 'number') return String(value)
  let index = 0
  while (index < value.length && (value.charCodeAt(index) <= 31 || /\s/.test(value.charAt(index)))) index++
  const formula = index < value.length && '=+-@'.includes(value.charAt(index))
  const safe = formula || ['\t', '\r', '\n'].includes(value.charAt(0)) ? "'" + value : value
  return '"' + safe.replaceAll('"', '""') + '"'
}
