<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use DomainException;
use ScBms\Domain\Money;
use ScBms\Framework\Database;
use ScBms\Framework\HttpException;
use ScBms\Models\InvoiceRecord;
use ScBms\Posting\DocumentLine;
use ScBms\Posting\PostingService;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Repositories\Interfaces\INumberSequenceRepository;
use ScBms\Services\Interfaces\IJournalService;
use ScBms\Vat\VatCode;

/**
 * Full credit note (creditnota) for an issued invoice: own number in the same series,
 * a reference to the original, negative amounts, and a reversing journal entry.
 * The original invoice is never changed except for its status.
 */
final class CreditNoteService
{
    public function __construct(
        private readonly Database $db,
        private readonly IInvoiceRepository $invoices,
        private readonly INumberSequenceRepository $numbers,
        private readonly IJournalService $journal,
    ) {
    }

    /** @return array{id: int, number: string, totalCents: int} */
    public function credit(int $companyId, int $userId, int $invoiceId, DateTimeImmutable $date): array
    {
        $original = $this->invoices->findDetail($companyId, $invoiceId);
        if ($original === null) {
            throw new HttpException(404, 'not_found', 'Invoice not found.');
        }
        if ($original['status'] === 'credited' || $original['credits_invoice_id'] !== null) {
            throw new DomainException('This invoice has already been credited or is itself a credit note.');
        }
        return $this->db->transaction(fn () => $this->book($companyId, $userId, $original, $date));
    }

    /** @param array<string, mixed> $original */
    private function book(int $companyId, int $userId, array $original, DateTimeImmutable $date): array
    {
        $number = sprintf('%s-%04d', $date->format('Y'), $this->numbers->next($companyId, 'invoice', (int) $date->format('Y')));
        $lines = $this->lines($original['lines']);
        $entry = (new PostingService())->salesInvoice($companyId, $date, $number, $lines)->reversal($date, "creditnota {$number} voor factuur {$original['invoice_number']}");
        $entryNumber = $this->journal->post($entry, $userId);
        $negative = array_map(static fn (DocumentLine $l) => new DocumentLine($l->description, $l->net->negate(), $l->vatCode, $l->accountCode), $lines);
        $total = Money::cents(-(int) $original['total_cents']);
        $notes = "Creditnota voor factuur {$original['invoice_number']}.";
        $id = $this->invoices->save(new InvoiceRecord($companyId, (int) $original['contact_id'], $number, $date, $date, $date, $notes, $negative, $total, $entryNumber));
        $this->invoices->markCredited($companyId, (int) $original['id'], $id);
        return ['id' => $id, 'number' => $number, 'totalCents' => $total->cents];
    }

    /**
     * @param list<array<string, mixed>> $rows
     * @return list<DocumentLine>
     */
    private function lines(array $rows): array
    {
        return array_map(static fn (array $r): DocumentLine => new DocumentLine(
            (string) $r['description'], Money::cents((int) $r['net_cents']), VatCode::from((string) $r['vat_code']), (string) $r['account_code'],
        ), $rows);
    }
}
