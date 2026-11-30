<?php

declare(strict_types=1);

namespace ScBms\Compliance;

use DateTimeImmutable;
use ScBms\Posting\DocumentLine;

/** The fields of a sales invoice that the Dutch invoice requirements look at. */
final readonly class InvoiceData
{
    /** @param list<DocumentLine> $lines */
    public function __construct(
        public string $number,
        public ?DateTimeImmutable $invoiceDate,
        public ?DateTimeImmutable $supplyDate,
        public string $sellerName,
        public string $sellerAddress,
        public string $sellerVatNumber,
        public string $sellerKvk,
        public string $customerName,
        public string $customerAddress,
        public string $customerVatNumber,
        public array $lines,
        public string $notes = '',
    ) {
    }
}
