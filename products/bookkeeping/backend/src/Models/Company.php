<?php

declare(strict_types=1);

namespace ScBms\Models;

use DateTimeImmutable;
use ScBms\Domain\FilingFrequency;

final readonly class Company
{
    public function __construct(
        public ?int $id,
        public string $name,
        public string $address,
        public string $kvkNumber,
        public string $vatNumber,
        public FilingFrequency $filingFrequency,
        public DateTimeImmutable $bookkeepingStart,
        public string $iban = '',
        public string $email = '',
    ) {
    }
}
