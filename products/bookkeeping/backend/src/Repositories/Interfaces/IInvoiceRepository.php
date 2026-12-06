<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Models\InvoiceRecord;

interface IInvoiceRepository
{
    public function save(InvoiceRecord $invoice): int;

    /** @return list<array<string, mixed>> newest first, with customer name */
    public function listForCompany(int $companyId): array;

    /** @return array<string, mixed>|null header with customer details and 'lines', or null if not in this company */
    public function findDetail(int $companyId, int $invoiceId): ?array;

    /** @return list<array{id: int, invoice_number: string, total_cents: int}> issued and not yet paid */
    public function openInvoices(int $companyId): array;

    /** The original becomes 'credited'; the credit note is settled against it. */
    public function markCredited(int $companyId, int $invoiceId, int $creditNoteId): void;

    public function markSent(int $companyId, int $invoiceId): void;

    public function numberExists(int $companyId, string $number): bool;

    /** @return list<array<string, mixed>> invoices from before the bookkeeping start, with customer name */
    public function openingInvoices(int $companyId): array;

    public function markPaid(int $companyId, int $invoiceId): void;

    /** @return array{count: int, total_cents: int} */
    public function openTotals(int $companyId): array;
}
