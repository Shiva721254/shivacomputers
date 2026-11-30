<?php

declare(strict_types=1);

namespace ScBms\Compliance;

use DateTimeImmutable;
use ScBms\Domain\Money;

final readonly class SuppletieAdvice
{
    public function __construct(
        public bool $fileSuppletie,
        public bool $includeInNextReturn,
        public Money $difference,
        public ?DateTimeImmutable $deadline,
    ) {
    }
}
