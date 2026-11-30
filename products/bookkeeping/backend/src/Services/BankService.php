<?php

declare(strict_types=1);

namespace ScBms\Services;

use InvalidArgumentException;
use ScBms\Bank\BankTransaction;
use ScBms\Bank\Camt053Parser;
use ScBms\Bank\PaymentMatcher;
use ScBms\Framework\Database;
use ScBms\Framework\ValidationException;
use ScBms\Posting\PostingService;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Services\Interfaces\IJournalService;

/** Imports a bank statement and books the customer payments it can match with certainty. */
final class BankService
{
    public function __construct(
        private readonly Database $db,
        private readonly IBankTransactionRepository $transactions,
        private readonly IInvoiceRepository $invoices,
        private readonly IJournalService $journal,
    ) {
    }

    /** @return array{imported: int, duplicates: int, matched: int} */
    public function import(int $companyId, int $userId, string $xml): array
    {
        $result = ['imported' => 0, 'duplicates' => 0, 'matched' => 0];
        foreach ($this->parse($xml) as $tx) {
            $id = $this->transactions->saveIfNew($companyId, $tx);
            if ($id === null) {
                $result['duplicates']++;
                continue;
            }
            $result['imported']++;
            $result['matched'] += (int) $this->tryMatch($companyId, $userId, $id, $tx);
        }
        return $result;
    }

    /** @return list<BankTransaction> */
    private function parse(string $xml): array
    {
        try {
            return (new Camt053Parser())->parse($xml);
        } catch (InvalidArgumentException) {
            throw new ValidationException(['file' => 'invalid_camt']);
        }
    }

    private function tryMatch(int $companyId, int $userId, int $id, BankTransaction $tx): bool
    {
        $invoice = (new PaymentMatcher())->match($tx, $this->invoices->openInvoices($companyId));
        if ($invoice === null) {
            return false;
        }
        $entry = (new PostingService())->customerPayment($companyId, $tx->bookingDate, $invoice['invoice_number'], $tx->amount);
        $this->db->transaction(function () use ($companyId, $userId, $id, $invoice, $entry): void {
            $this->transactions->markMatched($id, $invoice['id'], $this->journal->post($entry, $userId));
            $this->invoices->markPaid($companyId, $invoice['id']);
        });
        return true;
    }
}
