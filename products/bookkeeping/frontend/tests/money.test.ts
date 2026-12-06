import { describe, expect, it } from 'vitest'
import { centsToInput, parseAmount, vatCents } from '../src/money'

describe('money', () => {
  it('writes cents back as an input value that parses to the same amount', () => {
    expect(centsToInput(123456)).toBe('1234,56')
    expect(centsToInput(-1005)).toBe('-10,05')
    expect(centsToInput(0)).toBe('')
    expect(parseAmount(centsToInput(98701))).toBe(98701)
  })

  it('parses Dutch and English notation into cents', () => {
    expect(parseAmount('1.234,56')).toBe(123456)
    expect(parseAmount('1234.56')).toBe(123456)
    expect(parseAmount('12')).toBe(1200)
    expect(Number.isNaN(parseAmount('abc'))).toBe(true)
  })

  it('rounds VAT like the backend (half away from zero)', () => {
    expect(vatCents(50, 'sales_21')).toBe(11)
    expect(vatCents(-50, 'sales_21')).toBe(-11)
    expect(vatCents(10000, 'sales_eu_services')).toBe(0)
  })
})
