// Spending analytics: the period choices of the filter, as from/to dates ("" = open end).

export type PeriodPreset = 'thisMonth' | 'last3Months' | 'last12Months' | 'thisYear' | 'lastYear' | 'all' | 'custom'

export interface Period { from: string; to: string }

export const PERIOD_PRESETS: readonly PeriodPreset[] = ['thisMonth', 'last3Months', 'last12Months', 'thisYear', 'lastYear', 'all', 'custom']

function iso(year: number, monthIndex: number, day: number): string {
  const date = new Date(Date.UTC(year, monthIndex, day))
  return date.toISOString().slice(0, 10)
}

/** The from/to dates for a preset, counted from `today` (custom keeps what the user typed). */
export function periodFor(preset: PeriodPreset, today: Date, custom: Period): Period {
  const y = today.getFullYear()
  const m = today.getMonth()
  const end = iso(y, m, today.getDate())
  const presets: Record<PeriodPreset, Period> = {
    thisMonth: { from: iso(y, m, 1), to: end },
    last3Months: { from: iso(y, m - 2, 1), to: end },
    last12Months: { from: iso(y, m - 11, 1), to: end },
    thisYear: { from: iso(y, 0, 1), to: end },
    lastYear: { from: iso(y - 1, 0, 1), to: iso(y - 1, 11, 31) },
    all: { from: '', to: '' },
    custom,
  }
  return presets[preset]
}

/** Bar length in percent of the largest value, at least 1% so a small payee stays visible. */
export function barPercent(value: number, largest: number): number {
  if (largest <= 0) {
    return 0
  }
  return Math.max(1, Math.round((value / largest) * 100))
}
