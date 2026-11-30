<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use InvalidArgumentException;
use PHPUnit\Framework\TestCase;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\FilingFrequency;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Posting\DocumentLine;
use ScBms\Posting\PostingService;
use ScBms\Vat\VatCode;
use ScBms\Vat\VatReturn;
use ScBms\Vat\VatReturnCalculator;

final class PostingAndVatTest extends TestCase
{
    public function testUnbalancedEntryIsRefused(): void
    {
        $this->expectException(InvalidArgumentException::class);
        new JournalEntry(1, $this->d('2027-01-02'), 'x', [
            JournalLine::debit(C::BANK, Money::cents(100)),
            JournalLine::credit(C::EQUITY, Money::cents(99)),
        ]);
    }

    public function testInvoiceEntryHasReceivableRevenueAndVat(): void
    {
        $entry = (new PostingService())->salesInvoice(1, $this->d('2027-01-10'), '2027-001', [
            $this->line('PC repair', '100', VatCode::SalesHigh, C::REVENUE_DEFAULT),
        ]);
        self::assertSame(C::RECEIVABLES, $entry->lines[0]->accountCode);
        self::assertSame(12100, $entry->lines[0]->debit->cents);
        self::assertSame(10000, $entry->lines[1]->credit->cents);
        self::assertSame(2100, $entry->lines[2]->credit->cents);
    }

    public function testReversalSwapsDebitAndCredit(): void
    {
        $entry = (new PostingService())->customerPayment(1, $this->d('2027-02-01'), '2027-001', Money::cents(12100));
        $reversal = $entry->reversal($this->d('2027-04-02'), 'double payment');
        self::assertSame(12100, $reversal->lines[0]->credit->cents);
        self::assertStringStartsWith('Correctie', $reversal->description);
    }

    public function testSaleCodeOnPurchaseIsRefused(): void
    {
        $this->expectException(InvalidArgumentException::class);
        (new PostingService())->purchase(1, $this->d('2027-01-02'), 'X', [$this->line('Hosting', '10', VatCode::SalesHigh, '4100')]);
    }

    public function testQuarterReturnTotalsPerRubriek(): void
    {
        $return = $this->firstQuarterReturn();
        self::assertSame(100000, $return->base['1a']->cents);
        self::assertSame(21000, $return->vat['1a']->cents);
        self::assertSame(2000, $return->base['1b']->cents);
        self::assertSame(180, $return->vat['1b']->cents);
        self::assertSame(50000, $return->base['3b']->cents);
        self::assertSame(1000, $return->base['4b']->cents);
        self::assertSame(210, $return->vat['4b']->cents);
    }

    public function testQuarterReturnBalanceAndFormRounding(): void
    {
        $return = $this->firstQuarterReturn();
        self::assertSame(21390, $return->owed->cents);
        self::assertSame(1260, $return->reclaimable->cents);
        self::assertSame(20130, $return->balance()->cents);
        $form = $return->formFigures();
        self::assertSame(1, $form['1b_btw']);
        self::assertSame(13, $form['5b']);
        self::assertSame($form['5a'] - 13, $form['5g']);
    }

    private function firstQuarterReturn(): VatReturn
    {
        $quarter = FilingFrequency::Quarterly->periodContaining($this->d('2027-01-01'));
        return (new VatReturnCalculator())->calculate($this->quarterEntries(), $quarter);
    }

    /** @return list<JournalEntry> Q1 2027 plus one April entry that must be left out. */
    private function quarterEntries(): array
    {
        $svc = new PostingService();
        return [
            $svc->salesInvoice(1, $this->d('2027-01-10'), '2027-001', [
                $this->line('Website', '1000', VatCode::SalesHigh, C::REVENUE_DEFAULT),
                $this->line('Book', '20', VatCode::SalesLow, C::REVENUE_DEFAULT),
            ]),
            $svc->salesInvoice(1, $this->d('2027-02-10'), '2027-002', [$this->line('Consulting DE', '500', VatCode::SalesEuServices, '8010')]),
            $svc->purchase(1, $this->d('2027-03-01'), 'STRATO-77', [$this->line('Hosting', '50', VatCode::PurchaseHigh, '4100')], true),
            $svc->purchase(1, $this->d('2027-03-05'), 'GOOGLE-IE', [$this->line('Workspace', '10', VatCode::PurchaseFromEu, '4100')]),
            $svc->salesInvoice(1, $this->d('2027-04-01'), '2027-003', [$this->line('Later', '999', VatCode::SalesHigh, C::REVENUE_DEFAULT)]),
        ];
    }

    private function line(string $text, string $amount, VatCode $code, string $account): DocumentLine
    {
        return new DocumentLine($text, Money::fromString($amount), $code, $account);
    }

    private function d(string $date): DateTimeImmutable
    {
        return new DateTimeImmutable($date);
    }
}
