import { describe, expect, it } from 'vitest'
import { barPercent, periodFor } from '../src/spending'

describe('spending period presets', () => {
  const today = new Date(2026, 11, 9)
  const custom = { from: '2026-05-01', to: '2026-05-31' }

  it('counts months back from today, across the year boundary', () => {
    expect(periodFor('thisMonth', today, custom)).toEqual({ from: '2026-12-01', to: '2026-12-09' })
    expect(periodFor('last3Months', today, custom)).toEqual({ from: '2026-10-01', to: '2026-12-09' })
    expect(periodFor('last12Months', new Date(2026, 1, 15), custom)).toEqual({ from: '2025-03-01', to: '2026-02-15' })
  })

  it('gives whole calendar years, all time, or the typed dates', () => {
    expect(periodFor('lastYear', today, custom)).toEqual({ from: '2025-01-01', to: '2025-12-31' })
    expect(periodFor('all', today, custom)).toEqual({ from: '', to: '' })
    expect(periodFor('custom', today, custom)).toEqual(custom)
  })

  it('scales bars to the largest payee', () => {
    expect(barPercent(50, 200)).toBe(25)
    expect(barPercent(1, 100000)).toBe(1)
    expect(barPercent(5, 0)).toBe(0)
  })
})
