<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Bank\BankTransaction;

interface IBankTransactionRepository
{
    /** @return int|null the new id, or null when this statement line was imported before */
    public function saveIfNew(int $companyId, BankTransaction $tx): ?int;

    /** @return array<string, mixed>|null the line, only when it belongs to this company */
    public function find(int $companyId, int $id): ?array;

    public function markIgnored(int $id): void;

    public function markMatched(int $id, ?int $invoiceId, int $entryNumber): void;

    /** @return list<array<string, mixed>> newest first, with the matched invoice number */
    public function listForCompany(int $companyId): array;

    /** @return list<array<string, mixed>> lines booked from $from to $to inclusive (Y-m-d), oldest first */
    public function listBetween(int $companyId, string $from, string $to): array;
}
