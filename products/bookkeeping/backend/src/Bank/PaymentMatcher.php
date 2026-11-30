<?php

declare(strict_types=1);

namespace ScBms\Bank;

/**
 * Finds the open invoice a customer payment belongs to.
 * Safe rule: the amount must be exactly the invoice total AND the invoice number must
 * appear in the payment description. Anything less is left for the owner to decide.
 */
final class PaymentMatcher
{
    /**
     * @param list<array{id: int, invoice_number: string, total_cents: int}> $openInvoices
     * @return array{id: int, invoice_number: string, total_cents: int}|null
     */
    public function match(BankTransaction $tx, array $openInvoices): ?array
    {
        if ($tx->amount->cents <= 0) {
            return null;
        }
        $text = strtoupper($tx->description);
        foreach ($openInvoices as $invoice) {
            if ((int) $invoice['total_cents'] === $tx->amount->cents && str_contains($text, strtoupper($invoice['invoice_number']))) {
                return $invoice;
            }
        }
        return null;
    }
}
