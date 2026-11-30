<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use DateTimeImmutable;
use ScBms\Domain\Money;

interface IPurchaseRepository
{
    public function save(int $companyId, string $reference, DateTimeImmutable $date, Money $total, bool $paidFromBank, int $entryNumber): int;

    /** @return list<array<string, mixed>> newest first */
    public function listForCompany(int $companyId): array;
}
