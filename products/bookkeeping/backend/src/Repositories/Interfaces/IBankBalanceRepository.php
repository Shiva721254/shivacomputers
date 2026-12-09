<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface IBankBalanceRepository
{
    /** Remembers a statement's closing balance; importing the same statement again changes nothing. */
    public function save(int $companyId, string $date, int $amountCents): void;

    /** @return array{date: string, amountCents: int}|null the newest known closing balance */
    public function latest(int $companyId): ?array;
}
