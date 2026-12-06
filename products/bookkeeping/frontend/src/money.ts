// Money is handled in integer cents, exactly like the backend.

const formatter = new Intl.NumberFormat('nl-NL', { style: 'currency', currency: 'EUR' })

export function formatCents(cents: number): string {
  return formatter.format(cents / 100)
}

/** "1.234,56", "1234.56" or "12" → cents; NaN when invalid. */
export function parseAmount(input: string): number {
  const normalised = input.trim().replace(/\.(?=\d{3}(\D|$))/g, '').replace(',', '.')
  if (!/^-?\d+(\.\d{1,2})?$/.test(normalised)) {
    return Number.NaN
  }
  return Math.round(Number(normalised) * 100)
}

/** Cents → "1234,56" for an input field; "" for zero. */
export function centsToInput(cents: number): string {
  if (cents === 0) {
    return ''
  }
  const sign = cents < 0 ? '-' : ''
  const abs = Math.abs(cents)
  return `${sign}${Math.floor(abs / 100)},${String(abs % 100).padStart(2, '0')}`
}

export const VAT_RATES: Record<string, number> = {
  sales_21: 21, sales_9: 9, purchase_21: 21, purchase_9: 9,
}

/** VAT in cents for a net amount, rounded half away from zero like the backend. */
export function vatCents(netCents: number, vatCode: string): number {
  const rate = VAT_RATES[vatCode] ?? 0
  const raw = Math.abs(netCents * rate) / 100
  return Math.sign(netCents) * Math.round(raw)
}
