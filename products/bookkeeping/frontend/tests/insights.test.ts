import { describe, expect, it } from 'vitest'
import { alertText, categoryLabel, fillTemplate, scaleY } from '../src/insights'
import { formatCents } from '../src/money'

describe('bank insights helpers', () => {
  it('fills every placeholder, also repeated ones', () => {
    expect(fillTemplate('{a} and {a} or {b}', { a: 'x', b: 'y' })).toBe('x and x or y')
  })

  it('writes alerts as plain sentences', () => {
    const price = { key: 'k', kind: 'price_increase' as const, date: '2026-03-05', payee: 'Netflix', details: { fromCents: 1399, toCents: 1599 } }
    expect(alertText(price)).toBe(`Netflix became more expensive: ${formatCents(1399)} → ${formatCents(1599)} (paid on 05-03-2026).`)
    const overdue = { key: 'k', kind: 'overdue_invoice' as const, date: '2026-03-01', payee: 'Klant BV', details: { invoiceNumber: '2026-0001', amountCents: 12100, daysOverdue: 24 } }
    expect(alertText(overdue)).toBe(`Invoice 2026-0001 to Klant BV (${formatCents(12100)}) is 24 days overdue.`)
  })

  it('names categories and keeps zero inside the chart', () => {
    expect(categoryLabel('vehicle_travel')).toBe('Car & travel')
    const y = scaleY([100, 300], 100)
    expect([y(320), y(80)]).toEqual([0, 100])
    const withNegative = scaleY([-100, 100], 100)
    expect(withNegative(0)).toBe(50)
  })
})
