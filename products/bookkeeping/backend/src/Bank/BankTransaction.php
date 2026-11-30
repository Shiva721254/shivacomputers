<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;
use ScBms\Domain\Money;

/** One line of a bank statement. Positive amount = money in, negative = money out. */
final readonly class BankTransaction
{
    public function __construct(
        public string $externalId,
        public DateTimeImmutable $bookingDate,
        public Money $amount,
        public string $counterparty,
        public string $iban,
        public string $description,
    ) {
    }
}
