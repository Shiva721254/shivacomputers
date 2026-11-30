import { language } from './index'

// Labels for the btw codes the backend knows (src/Vat/VatCode.php).
const labels: Record<string, [string, string]> = {
  sales_21: ['21% VAT', '21% btw'],
  sales_9: ['9% VAT', '9% btw'],
  sales_0: ['0% VAT', '0% btw'],
  sales_exempt: ['Exempt from VAT', 'Vrijgesteld van btw'],
  sales_rc_nl: ['Reverse charge (NL)', 'Btw verlegd (NL)'],
  sales_eu_services: ['EU business customer – services', 'EU-zakelijke klant – diensten'],
  sales_eu_goods: ['EU business customer – goods', 'EU-zakelijke klant – goederen'],
  sales_export: ['Export outside the EU', 'Export buiten de EU'],
  purchase_21: ['21% VAT', '21% btw'],
  purchase_9: ['9% VAT', '9% btw'],
  purchase_none: ['No VAT', 'Geen btw'],
  purchase_rc_nl: ['Reverse charge (NL)', 'Btw verlegd (NL)'],
  purchase_eu: ['From an EU supplier', 'Van EU-leverancier'],
  purchase_non_eu: ['From outside the EU', 'Van buiten de EU'],
}

export function vatCodeLabel(code: string): string {
  const pair = labels[code] ?? [code, code]
  return language.value === 'en' ? pair[0] : pair[1]
}

export function vatCodes(kind: 'sales' | 'purchase'): string[] {
  return Object.keys(labels).filter((code) => code.startsWith(kind))
}
