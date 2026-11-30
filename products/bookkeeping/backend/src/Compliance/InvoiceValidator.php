<?php

declare(strict_types=1);

namespace ScBms\Compliance;

/**
 * Checks a sales invoice against the Dutch invoice requirements before it may be sent.
 * An empty result means the invoice may be issued.
 */
final class InvoiceValidator
{
    /** @return list<Issue> */
    public function validate(InvoiceData $i): array
    {
        $issues = [];
        $required = [
            'number' => $i->number, 'seller_name' => $i->sellerName, 'seller_address' => $i->sellerAddress,
            'seller_vat_number' => $i->sellerVatNumber, 'seller_kvk' => $i->sellerKvk,
            'customer_name' => $i->customerName, 'customer_address' => $i->customerAddress,
        ];
        foreach ($required as $field => $value) {
            if (trim($value) === '') {
                $issues[] = new Issue("missing_{$field}", "Required field missing: {$field}.");
            }
        }
        if ($i->invoiceDate === null) {
            $issues[] = new Issue('missing_invoice_date', 'The invoice date is required.');
        }
        if ($i->supplyDate === null) {
            $issues[] = new Issue('missing_supply_date', 'The date of supply or service is required.');
        }
        if ($i->sellerVatNumber !== '' && preg_match('/^NL\d{9}B\d{2}$/', strtoupper(str_replace([' ', '.'], '', $i->sellerVatNumber))) !== 1) {
            $issues[] = new Issue('invalid_seller_vat_number', 'Seller btw-identificatienummer has the wrong format (NL000000000B00).');
        }
        if ($i->lines === []) {
            $issues[] = new Issue('no_lines', 'An invoice needs at least one line.');
        }
        foreach ($i->lines as $n => $line) {
            if (trim($line->description) === '') {
                $issues[] = new Issue('line_without_description', 'Line ' . ($n + 1) . ' needs a description of the goods or service.');
            }
            if (!$line->vatCode->isSale()) {
                $issues[] = new Issue('purchase_code_on_sale', 'Line ' . ($n + 1) . ' uses a purchase btw code.');
            }
            if ($line->vatCode->requiresCustomerVatNumber() && trim($i->customerVatNumber) === '') {
                $issues[] = new Issue('missing_customer_vat_number', "Reverse charge needs the customer's btw-nummer on the invoice.");
            }
            $note = $line->vatCode->requiredInvoiceNote();
            if ($note !== null && stripos($i->notes, $note) === false) {
                $issues[] = new Issue('missing_reverse_charge_note', "The invoice must state \"{$note}\".");
            }
        }
        return array_values(array_unique($issues, SORT_REGULAR));
    }
}
