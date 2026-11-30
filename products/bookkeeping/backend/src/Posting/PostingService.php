<?php

declare(strict_types=1);

namespace ScBms\Posting;

use DateTimeImmutable;
use InvalidArgumentException;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;

/**
 * Turns business events (an invoice, a receipt, a payment) into balanced journal entries.
 */
final class PostingService
{
    /** @param list<DocumentLine> $lines */
    public function salesInvoice(int $companyId, DateTimeImmutable $date, string $number, array $lines): JournalEntry
    {
        $this->assertKind($lines, sale: true);
        $journal = [];
        $total = Money::zero();
        foreach ($lines as $l) {
            $journal[] = JournalLine::credit($l->accountCode, $l->net, $l->vatCode, $l->net);
            $total = $total->add($l->net);
            if ($l->vatCode->vatOnInvoice()) {
                $journal[] = JournalLine::credit(C::VAT_PAYABLE, $l->vat(), $l->vatCode);
                $total = $total->add($l->vat());
            }
        }
        array_unshift($journal, JournalLine::debit(C::RECEIVABLES, $total));
        return new JournalEntry($companyId, $date, "Verkoopfactuur {$number}", $journal, $number);
    }

    /** @param list<DocumentLine> $lines */
    public function purchase(int $companyId, DateTimeImmutable $date, string $reference, array $lines, bool $paidFromBank = false): JournalEntry
    {
        $this->assertKind($lines, sale: false);
        $journal = [];
        $toPay = Money::zero();
        foreach ($lines as $l) {
            $journal[] = JournalLine::debit($l->accountCode, $l->net, $l->vatCode, $l->net);
            $toPay = $toPay->add($l->net);
            array_push($journal, ...$this->purchaseVatLines($l));
            if ($l->vatCode->vatOnInvoice()) {
                $toPay = $toPay->add($l->vat());
            }
        }
        $journal[] = JournalLine::credit($paidFromBank ? C::BANK : C::PAYABLES, $toPay);
        return new JournalEntry($companyId, $date, "Inkoop {$reference}", $journal, $reference);
    }

    /** @return list<JournalLine> */
    private function purchaseVatLines(DocumentLine $line): array
    {
        if ($line->vatCode->vatOnInvoice()) {
            return [JournalLine::debit(C::VAT_RECLAIMABLE, $line->vat(), $line->vatCode)];
        }
        if ($line->vatCode->isSelfAssessed()) {
            return [
                JournalLine::debit(C::VAT_RECLAIMABLE, $line->vat(), $line->vatCode),
                JournalLine::credit(C::VAT_SELF_ASSESSED, $line->vat(), $line->vatCode),
            ];
        }
        return [];
    }

    public function customerPayment(int $companyId, DateTimeImmutable $date, string $invoiceNumber, Money $amount): JournalEntry
    {
        return new JournalEntry($companyId, $date, "Betaling factuur {$invoiceNumber}", [
            JournalLine::debit(C::BANK, $amount),
            JournalLine::credit(C::RECEIVABLES, $amount),
        ], $invoiceNumber);
    }

    /** @param list<DocumentLine> $lines */
    private function assertKind(array $lines, bool $sale): void
    {
        if ($lines === []) {
            throw new InvalidArgumentException('A document needs at least one line.');
        }
        foreach ($lines as $l) {
            if ($l->vatCode->isSale() !== $sale) {
                throw new InvalidArgumentException("Btw code {$l->vatCode->value} does not fit this document.");
            }
        }
    }
}
