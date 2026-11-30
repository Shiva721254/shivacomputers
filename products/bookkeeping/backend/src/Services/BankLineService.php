<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use DomainException;
use ScBms\Bank\GrossAmountSplitter;
use ScBms\Domain\Money;
use ScBms\Framework\Database;
use ScBms\Framework\HttpException;
use ScBms\Framework\Input;
use ScBms\Framework\ValidationException;
use ScBms\Posting\DocumentLine;
use ScBms\Posting\PostingService;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Repositories\Interfaces\IPurchaseRepository;
use ScBms\Services\Interfaces\IJournalService;
use ScBms\Vat\VatCode;

/** The owner's decisions on bank lines the import could not match by itself. */
final class BankLineService
{
    public function __construct(
        private readonly Database $db,
        private readonly IBankTransactionRepository $transactions,
        private readonly IInvoiceRepository $invoices,
        private readonly IPurchaseRepository $purchases,
        private readonly IJournalService $journal,
    ) {
    }

    /** Money out → a cost (receipt) paid from the bank. Data: vatCode, accountCode, description. */
    public function bookExpense(int $companyId, int $userId, int $lineId, array $data): void
    {
        $tx = $this->openLine($companyId, $lineId);
        $gross = Money::cents(-(int) $tx['amount_cents']);
        if ($gross->cents <= 0) {
            throw new DomainException('Only money going out can be booked as a cost.');
        }
        $line = $this->expenseLine($data, $gross, (string) $tx['counterparty']);
        $date = new DateTimeImmutable((string) $tx['booking_date']);
        $entry = (new PostingService())->purchase($companyId, $date, (string) $tx['counterparty'], [$line], true);
        $this->db->transaction(function () use ($companyId, $userId, $lineId, $tx, $date, $gross, $entry): void {
            $entryNumber = $this->journal->post($entry, $userId);
            $this->purchases->save($companyId, mb_substr((string) $tx['counterparty'], 0, 60), $date, $gross, true, $entryNumber);
            $this->transactions->markMatched($lineId, null, $entryNumber);
        });
    }

    /** Money in → payment of a specific open invoice (the amount must be the invoice total). */
    public function matchInvoice(int $companyId, int $userId, int $lineId, int $invoiceId): void
    {
        $tx = $this->openLine($companyId, $lineId);
        $invoice = current(array_filter($this->invoices->openInvoices($companyId), static fn (array $i): bool => $i['id'] === $invoiceId));
        if ($invoice === false || $invoice['total_cents'] !== (int) $tx['amount_cents']) {
            throw new DomainException('The amount must equal the total of an open invoice.');
        }
        $date = new DateTimeImmutable((string) $tx['booking_date']);
        $entry = (new PostingService())->customerPayment($companyId, $date, $invoice['invoice_number'], Money::cents($invoice['total_cents']));
        $this->db->transaction(function () use ($companyId, $userId, $lineId, $invoiceId, $entry): void {
            $this->transactions->markMatched($lineId, $invoiceId, $this->journal->post($entry, $userId));
            $this->invoices->markPaid($companyId, $invoiceId);
        });
    }

    /** Not bookkeeping-relevant here, e.g. a transfer between your own accounts. */
    public function ignore(int $companyId, int $lineId): void
    {
        $this->openLine($companyId, $lineId);
        $this->transactions->markIgnored($lineId);
    }

    /** @return array<string, mixed> */
    private function openLine(int $companyId, int $lineId): array
    {
        $tx = $this->transactions->find($companyId, $lineId);
        if ($tx === null) {
            throw new HttpException(404, 'not_found', 'Bank line not found.');
        }
        if ($tx['status'] !== 'unmatched') {
            throw new DomainException('This bank line has already been handled.');
        }
        return $tx;
    }

    /** @param array<string, mixed> $data */
    private function expenseLine(array $data, Money $gross, string $counterparty): DocumentLine
    {
        $in = new Input($data);
        $code = VatCode::tryFrom($in->text('vatCode'));
        $account = $in->text('accountCode', false, 10) ?: '4000';
        $description = $in->text('description', false) ?: $counterparty;
        if ($code === null || $code->isSale()) {
            throw new ValidationException(['vatCode' => 'invalid_choice']);
        }
        $in->throwIfInvalid();
        return new DocumentLine($description, (new GrossAmountSplitter())->net($gross, $code), $code, $account);
    }
}
