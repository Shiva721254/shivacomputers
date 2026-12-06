export interface Company {
  id: number
  name: string
  role: string
}

export interface Contact {
  id: number
  kind: 'customer' | 'supplier' | 'both'
  name: string
  address: string
  email: string
  vatNumber: string
  country: string
}

export interface InvoiceRow {
  id: number
  invoice_number: string
  invoice_date: string
  due_date: string
  total_cents: number
  status: 'issued' | 'paid' | 'credited'
  sent_at: string | null
  is_opening?: number | string
  customer: string
}

export interface PurchaseRow {
  id: number
  reference: string
  purchase_date: string
  total_cents: number
  paid_from_bank: number
  document_id: number | null
}

export interface Dashboard {
  bankCents: number
  receivableCents: number
  openInvoices: number
  vatToReserveCents: number
  profitYearToDateCents: number
  nextVatDeadline: string
}

export interface VatReturn {
  period: string
  frequency: string
  deadline: string
  baseCents: Record<string, number>
  vatCents: Record<string, number>
  owedCents: number
  reclaimableCents: number
  balanceCents: number
  form: Record<string, number>
  filed: boolean
  previousDate: string
  nextDate: string
  kor: { status: 'ok' | 'warning' | 'exceeded'; turnoverCents: number; thresholdCents: number } | null
}

export interface DocumentLineInput {
  description: string
  amount: string
  vatCode: string
}

export interface OpeningBalanceAccount {
  code: string
  nameNl: string
  nameEn: string
  type: 'asset' | 'liability'
  amountCents: number
}

export interface OpeningBalance {
  date: string
  posted: boolean
  equityCents: number
  accounts: OpeningBalanceAccount[]
  entryNumber?: number | null
}
