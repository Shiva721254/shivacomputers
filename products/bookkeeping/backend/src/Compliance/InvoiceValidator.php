<?php

declare(strict_types=1);

namespace ScBms\Compliance;

use ScBms\Posting\DocumentLine;

/**
 * Checks a sales invoice against the Dutch invoice requirements before it may be sent.
 * An empty result means the invoice may be issued.
 */
final class InvoiceValidator
{
    private const VAT_NUMBER_PATTERN = '/^NL\d{9}B\d{2}$/';

    /** @return list<Issue> */
    public function validate(InvoiceData $invoice): array
    {
        $issues = array_merge(
            $this->requiredFieldIssues($invoice),
            $this->dateIssues($invoice),
            $this->sellerVatNumberIssues($invoice),
            $this->lineIssues($invoice),
        );
        return array_values(array_unique($issues, SORT_REGULAR));
    }

    /** @return list<Issue> */
    private function requiredFieldIssues(InvoiceData $i): array
    {
        $required = [
            'number' => $i->number, 'seller_name' => $i->sellerName, 'seller_address' => $i->sellerAddress,
            'seller_vat_number' => $i->sellerVatNumber, 'seller_kvk' => $i->sellerKvk,
            'customer_name' => $i->customerName, 'customer_address' => $i->customerAddress,
        ];
        $missing = array_keys(array_filter($required, fn (string $value) => trim($value) === ''));
        return array_map(fn (string $field) => new Issue("missing_{$field}", "Required field missing: {$field}."), $missing);
    }

    /** @return list<Issue> */
    private function dateIssues(InvoiceData $i): array
    {
        $issues = [];
        if ($i->invoiceDate === null) {
            $issues[] = new Issue('missing_invoice_date', 'The invoice date is required.');
        }
        if ($i->supplyDate === null) {
            $issues[] = new Issue('missing_supply_date', 'The date of supply or service is required.');
        }
        return $issues;
    }

    /** @return list<Issue> */
    private function sellerVatNumberIssues(InvoiceData $i): array
    {
        $normalised = strtoupper(str_replace([' ', '.'], '', $i->sellerVatNumber));
        if ($normalised === '' || preg_match(self::VAT_NUMBER_PATTERN, $normalised) === 1) {
            return [];
        }
        return [new Issue('invalid_seller_vat_number', 'Seller btw-identificatienummer has the wrong format (NL000000000B00).')];
    }

    /** @return list<Issue> */
    private function lineIssues(InvoiceData $i): array
    {
        if ($i->lines === []) {
            return [new Issue('no_lines', 'An invoice needs at least one line.')];
        }
        $issues = [];
        foreach ($i->lines as $index => $line) {
            array_push($issues, ...$this->issuesForLine($line, $index + 1, $i));
        }
        return $issues;
    }

    /** @return list<Issue> */
    private function issuesForLine(DocumentLine $line, int $number, InvoiceData $i): array
    {
        $issues = [];
        if (trim($line->description) === '') {
            $issues[] = new Issue('line_without_description', "Line {$number} needs a description of the goods or service.");
        }
        if (!$line->vatCode->isSale()) {
            $issues[] = new Issue('purchase_code_on_sale', "Line {$number} uses a purchase btw code.");
        }
        return array_merge($issues, $this->reverseChargeIssues($line, $i));
    }

    /** @return list<Issue> */
    private function reverseChargeIssues(DocumentLine $line, InvoiceData $i): array
    {
        $issues = [];
        if ($line->vatCode->requiresCustomerVatNumber() && trim($i->customerVatNumber) === '') {
            $issues[] = new Issue('missing_customer_vat_number', "Reverse charge needs the customer's btw-nummer on the invoice.");
        }
        $note = $line->vatCode->requiredInvoiceNote();
        if ($note !== null && stripos($i->notes, $note) === false) {
            $issues[] = new Issue('missing_reverse_charge_note', "The invoice must state \"{$note}\".");
        }
        return $issues;
    }
}
