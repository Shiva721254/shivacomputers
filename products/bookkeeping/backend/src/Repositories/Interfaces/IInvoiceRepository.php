<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Models\InvoiceRecord;

interface IInvoiceRepository
{
    public function save(InvoiceRecord $invoice): int;

    /** @return list<array<string, mixed>> newest first, with customer name */
    public function listForCompany(int $companyId): array;

    /** @return array{count: int, total_cents: int} */
    public function openTotals(int $companyId): array;
}
