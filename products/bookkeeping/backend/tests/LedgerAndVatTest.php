<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use DomainException;
use InvalidArgumentException;
use PHPUnit\Framework\TestCase;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\FilingFrequency;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Posting\DocumentLine;
use ScBms\Posting\Ledger;
use ScBms\Posting\PostingService;
use ScBms\Vat\VatCode;
use ScBms\Vat\VatReturnCalculator;

final class LedgerAndVatTest extends TestCase
{
    private function ledger(string $company = 'shiva'): Ledger
    {
        return new Ledger($company, C::dutchDefault());
    }

    private function d(string $date): DateTimeImmutable
    {
        return new DateTimeImmutable($date);
    }

    public function testUnbalancedEntryIsRefused(): void
    {
        $this->expectException(InvalidArgumentException::class);
        new JournalEntry('shiva', $this->d('2027-01-02'), 'x', [
            JournalLine::debit(C::BANK, Money::cents(100)),
            JournalLine::credit(C::EQUITY, Money::cents(99)),
        ]);
    }

    public function testInvoicePostsReceivableRevenueAndVat(): void
    {
        $ledger = $this->ledger();
        $entry = (new PostingService())->salesInvoice('shiva', $this->d('2027-01-10'), '2027-001', [
            new DocumentLine('PC repair', Money::fromString('100'), VatCode::SalesHigh, C::REVENUE_DEFAULT),
        ]);
        $ledger->post($entry);
        self::assertSame(12100, $ledger->balance(C::RECEIVABLES)->cents);
        self::assertSame(-10000, $ledger->balance(C::REVENUE_DEFAULT)->cents);
        self::assertSame(-2100, $ledger->balance(C::VAT_PAYABLE)->cents);
    }

    public function testOtherCompanyEntryIsRefused(): void
    {
        $this->expectException(DomainException::class);
        $this->ledger('a')->post(new JournalEntry('b', $this->d('2027-01-02'), 'x', [
            JournalLine::debit(C::BANK, Money::cents(1)),
            JournalLine::credit(C::EQUITY, Money::cents(1)),
        ]));
    }

    public function testLockedPeriodRefusesPostingAndReversalCorrects(): void
    {
        $ledger = $this->ledger();
        $svc = new PostingService();
        $entry = $svc->customerPayment('shiva', $this->d('2027-02-01'), '2027-001', Money::cents(12100));
        $ledger->post($entry);
        $ledger->lock(FilingFrequency::Quarterly->periodContaining($this->d('2027-02-01')));
        try {
            $ledger->post($entry);
            self::fail('Locked period accepted a posting.');
        } catch (DomainException) {
        }
        $ledger->post($entry->reversal($this->d('2027-04-02'), 'double payment'));
        self::assertSame(0, $ledger->balance(C::BANK)->cents);
    }

    public function testQuarterReturnFromLedger(): void
    {
        $ledger = $this->ledger();
        $svc = new PostingService();
        $ledger->post($svc->salesInvoice('shiva', $this->d('2027-01-10'), '2027-001', [
            new DocumentLine('Website', Money::fromString('1000'), VatCode::SalesHigh, C::REVENUE_DEFAULT),
            new DocumentLine('Book', Money::fromString('20'), VatCode::SalesLow, C::REVENUE_DEFAULT),
        ]));
        $ledger->post($svc->salesInvoice('shiva', $this->d('2027-02-10'), '2027-002', [
            new DocumentLine('Consulting DE', Money::fromString('500'), VatCode::SalesEuServices, '8010'),
        ]));
        $ledger->post($svc->purchase('shiva', $this->d('2027-03-01'), 'STRATO-77', [
            new DocumentLine('Hosting', Money::fromString('50'), VatCode::PurchaseHigh, '4100'),
        ], paidFromBank: true));
        $ledger->post($svc->purchase('shiva', $this->d('2027-03-05'), 'GOOGLE-IE', [
            new DocumentLine('Workspace', Money::fromString('10'), VatCode::PurchaseFromEu, '4100'),
        ]));
        // next quarter: must not be included
        $ledger->post($svc->salesInvoice('shiva', $this->d('2027-04-01'), '2027-003', [
            new DocumentLine('Later', Money::fromString('999'), VatCode::SalesHigh, C::REVENUE_DEFAULT),
        ]));

        $return = (new VatReturnCalculator())->calculate($ledger, FilingFrequency::Quarterly->periodContaining($this->d('2027-01-01')));

        self::assertSame(100000, $return->base['1a']->cents);
        self::assertSame(21000, $return->vat['1a']->cents);
        self::assertSame(2000, $return->base['1b']->cents);
        self::assertSame(180, $return->vat['1b']->cents);
        self::assertSame(50000, $return->base['3b']->cents);
        self::assertSame(1000, $return->base['4b']->cents);
        self::assertSame(210, $return->vat['4b']->cents);
        self::assertSame(21390, $return->owed->cents);            // 210 + 1.80 + 2.10
        self::assertSame(1260, $return->reclaimable->cents);       // 10.50 + 2.10
        self::assertSame(20130, $return->balance()->cents);

        $form = $return->formFigures();
        self::assertSame(210, $form['1a_btw']);
        self::assertSame(1, $form['1b_btw']);                     // 1.80 rounded down
        self::assertSame(13, $form['5b']);                        // 12.60 rounded up
        self::assertSame($form['5a'] - 13, $form['5g']);
    }

    public function testVatAccountsReconcileWithReturn(): void
    {
        $ledger = $this->ledger();
        $svc = new PostingService();
        $ledger->post($svc->salesInvoice('shiva', $this->d('2027-01-10'), '1', [
            new DocumentLine('A', Money::fromString('333.33'), VatCode::SalesHigh, C::REVENUE_DEFAULT),
        ]));
        $return = (new VatReturnCalculator())->calculate($ledger, FilingFrequency::Yearly->periodContaining($this->d('2027-01-10')));
        self::assertSame(-$return->owed->cents, $ledger->balance(C::VAT_PAYABLE)->cents);
    }
}
