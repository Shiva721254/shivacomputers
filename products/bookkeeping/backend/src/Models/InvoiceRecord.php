<?php

declare(strict_types=1);

namespace ScBms\Models;

use DateTimeImmutable;
use ScBms\Domain\Money;
use ScBms\Posting\DocumentLine;

/** An issued sales invoice as stored: header, lines and the journal entry that booked it. */
final readonly class InvoiceRecord
{
    /** @param list<DocumentLine> $lines */
    public function __construct(
        public int $companyId,
        public int $contactId,
        public string $number,
        public DateTimeImmutable $invoiceDate,
        public DateTimeImmutable $supplyDate,
        public DateTimeImmutable $dueDate,
        public string $notes,
        public array $lines,
        public Money $total,
        public int $journalEntryNumber,
        public bool $isOpening = false,
    ) {
    }
}
