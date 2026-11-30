<?php

declare(strict_types=1);

namespace ScBms\Vat;

/**
 * A btw code chosen on an invoice or receipt line. Each code fixes the rate,
 * the aangifte rubriek, and whether the VAT is charged, reverse-charged or reclaimable.
 */
enum VatCode: string
{
    // Sales
    case SalesHigh = 'sales_21';
    case SalesLow = 'sales_9';
    case SalesZero = 'sales_0';
    case SalesExempt = 'sales_exempt';
    case SalesReverseChargeNl = 'sales_rc_nl';
    case SalesEuServices = 'sales_eu_services';
    case SalesEuGoods = 'sales_eu_goods';
    case SalesExport = 'sales_export';
    // Purchases
    case PurchaseHigh = 'purchase_21';
    case PurchaseLow = 'purchase_9';
    case PurchaseNoVat = 'purchase_none';
    case PurchaseReverseChargeNl = 'purchase_rc_nl';
    case PurchaseFromEu = 'purchase_eu';
    case PurchaseFromOutsideEu = 'purchase_non_eu';

    public function isSale(): bool
    {
        return str_starts_with($this->value, 'sales_');
    }

    /** VAT rate in basis points (21% = 2100). */
    public function rateBasisPoints(): int
    {
        return match ($this) {
            self::SalesHigh, self::PurchaseHigh, self::PurchaseReverseChargeNl, self::PurchaseFromEu, self::PurchaseFromOutsideEu => 2100,
            self::SalesLow, self::PurchaseLow => 900,
            default => 0,
        };
    }

    /** True when the VAT is shown on the invoice and paid by / to the counterparty. */
    public function vatOnInvoice(): bool
    {
        return in_array($this, [self::SalesHigh, self::SalesLow, self::PurchaseHigh, self::PurchaseLow], true);
    }

    /** True when the buyer self-assesses VAT (owed and, if allowed, reclaimed in the same return). */
    public function isSelfAssessed(): bool
    {
        return in_array($this, [self::PurchaseReverseChargeNl, self::PurchaseFromEu, self::PurchaseFromOutsideEu], true);
    }

    /** Rubriek for the net amount (and owed VAT) of this line, or null when it is not reported. */
    public function rubriek(): ?VatRubriek
    {
        return match ($this) {
            self::SalesHigh => VatRubriek::R1a,
            self::SalesLow => VatRubriek::R1b,
            self::SalesZero, self::SalesExempt, self::SalesReverseChargeNl => VatRubriek::R1e,
            self::SalesEuServices, self::SalesEuGoods => VatRubriek::R3b,
            self::SalesExport => VatRubriek::R3a,
            self::PurchaseReverseChargeNl => VatRubriek::R2a,
            self::PurchaseFromEu => VatRubriek::R4b,
            self::PurchaseFromOutsideEu => VatRubriek::R4a,
            self::PurchaseHigh, self::PurchaseLow, self::PurchaseNoVat => null,
        };
    }

    /** Text the invoice must show for this code, if any. */
    public function requiredInvoiceNote(): ?string
    {
        return match ($this) {
            self::SalesReverseChargeNl, self::SalesEuServices, self::SalesEuGoods => 'btw verlegd',
            default => null,
        };
    }

    /** Whether the customer's VAT number must be on the invoice. */
    public function requiresCustomerVatNumber(): bool
    {
        return in_array($this, [self::SalesReverseChargeNl, self::SalesEuServices, self::SalesEuGoods], true);
    }
}
