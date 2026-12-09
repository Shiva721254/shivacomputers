// Bank insights shown in the app: alerts, categories and the forecast chart. Pure helpers, easy to test.
import { formatDate } from './dates'
import { t } from './i18n'
import type { MessageKey } from './i18n/messages'
import { formatCents } from './money'

export const CATEGORIES = [
  'software_hosting', 'telecom_internet', 'hardware', 'office_supplies', 'vehicle_travel', 'marketing', 'education',
  'insurance', 'bank_fees', 'taxes', 'food_groceries', 'housing_utilities', 'media_entertainment', 'private', 'other', 'uncategorised',
] as const
export type Category = (typeof CATEGORIES)[number]

export type AlertKind = 'new_subscription' | 'price_increase' | 'missing_payment' | 'overdue_invoice'
export interface BankAlert {
  key: string; kind: AlertKind; date: string; payee: string; details: Record<string, string | number>
}

export interface ForecastItem { date: string; label: string; cents: number; type: 'invoice' | 'overdue_invoice' | 'subscription' }
export interface BalancePoint { date: string; balanceCents: number }
export interface Forecast {
  balanceSource: 'statement' | 'ledger'; balanceDate: string | null; today: string; startCents: number
  horizons: { days: number; inCents: number; outCents: number; endCents: number }[]
  weekly: BalancePoint[]; lowest: BalancePoint; items: ForecastItem[]
}

/** "Hello {name}" + {name: "Anna"} -> "Hello Anna" */
export function fillTemplate(text: string, values: Record<string, string>): string {
  return Object.entries(values).reduce((out, [name, value]) => out.split(`{${name}}`).join(value), text)
}

export function categoryLabel(category: string): string {
  return t(`cat_${category}` as MessageKey) ?? category
}

/** One readable sentence per alert, with amounts and dates formatted the Dutch way. */
export function alertText(alert: BankAlert): string {
  const d = alert.details
  const money = (key: string): string => formatCents(Number(d[key] ?? 0))
  return fillTemplate(t(`alert_${alert.kind}` as MessageKey), {
    payee: alert.payee, date: formatDate(alert.date), amount: money('amountCents'), from: money('fromCents'), to: money('toCents'),
    rhythm: d.rhythm ? t(`rhythm_${d.rhythm}` as MessageKey).toLowerCase() : '', invoice: String(d.invoiceNumber ?? ''), days: String(d.daysOverdue ?? ''),
  })
}

/**
 * Scales values to SVG y positions (0 = top). The axis fits the data with 10% room, so a balance that
 * moves from 4.300 to 5.200 is visible; zero is only included when a value goes below it.
 */
export function scaleY(values: number[], height: number): (value: number) => number {
  const low = Math.min(...values)
  const high = Math.max(...values)
  const room = (high - low) * 0.1 || Math.abs(high) * 0.1 || 1
  const max = high + room
  const min = low < 0 ? Math.min(low - room, 0) : Math.max(0, low - room)
  const span = max - min
  return (value: number) => Math.round(((max - value) / span) * height * 10) / 10
}
