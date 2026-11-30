import { describe, expect, it } from 'vitest'
import { formatDate } from '../src/dates'

describe('formatDate', () => {
  it('shows ISO dates the Dutch way', () => {
    expect(formatDate('2028-03-31')).toBe('31-03-2028')
    expect(formatDate('2027-01-05 10:00:00')).toBe('05-01-2027')
    expect(formatDate('')).toBe('')
  })
})
