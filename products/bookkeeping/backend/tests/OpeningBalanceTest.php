<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DomainException;
use PHPUnit\Framework\TestCase;
use ScBms\Domain\AccountType;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Domain\OpeningBalance;

final class OpeningBalanceTest extends TestCase
{
    private const TYPES = [
        C::BANK => AccountType::Asset, C::RECEIVABLES => AccountType::Asset, C::PAYABLES => AccountType::Liability,
        C::EQUITY => AccountType::Equity, C::REVENUE_DEFAULT => AccountType::Revenue,
    ];

    public function testEquityTakesTheDifference(): void
    {
        $lines = OpeningBalance::difference([C::BANK => $this->eur(2500), C::PAYABLES => $this->eur(300)], [], self::TYPES);
        self::assertSame([[C::BANK, 250000, 0], [C::PAYABLES, 0, 30000], [C::EQUITY, 0, 220000]], $this->flat($lines));
    }

    public function testOverdrawnBankIsCreditedAndEquityGoesNegative(): void
    {
        $lines = OpeningBalance::difference([C::BANK => $this->eur(-100)], [], self::TYPES);
        self::assertSame([[C::BANK, 0, 10000], [C::EQUITY, 10000, 0]], $this->flat($lines));
    }

    public function testSavingAgainBooksOnlyTheChange(): void
    {
        $current = [C::BANK => Money::cents(250000), C::RECEIVABLES => Money::cents(12100), C::EQUITY => Money::cents(-262100)];
        $lines = OpeningBalance::difference([C::BANK => $this->eur(2600)], $current, self::TYPES);
        self::assertSame([[C::BANK, 10000, 0], [C::EQUITY, 0, 10000]], $this->flat($lines));
    }

    public function testUnchangedAmountsBookNothing(): void
    {
        $current = [C::BANK => Money::cents(250000), C::EQUITY => Money::cents(-250000)];
        self::assertSame([], OpeningBalance::difference([C::BANK => $this->eur(2500)], $current, self::TYPES));
    }

    public function testEnteredEquityIsIgnored(): void
    {
        $lines = OpeningBalance::difference([C::BANK => $this->eur(10), C::EQUITY => $this->eur(999)], [], self::TYPES);
        self::assertSame([[C::BANK, 1000, 0], [C::EQUITY, 0, 1000]], $this->flat($lines));
    }

    public function testRevenueAccountIsRefused(): void
    {
        $this->expectException(DomainException::class);
        OpeningBalance::difference([C::REVENUE_DEFAULT => $this->eur(10)], [], self::TYPES);
    }

    public function testUnknownAccountIsRefused(): void
    {
        $this->expectException(DomainException::class);
        OpeningBalance::difference(['9999' => $this->eur(10)], [], self::TYPES);
    }

    public function testLiabilityIsShownAsAmountOwed(): void
    {
        self::assertSame(30000, OpeningBalance::toDisplay(Money::cents(-30000), AccountType::Liability)->cents);
        self::assertSame(-10000, OpeningBalance::toDisplay(Money::cents(-10000), AccountType::Asset)->cents);
    }

    private function eur(int $euros): Money
    {
        return Money::cents($euros * 100);
    }

    /**
     * @param list<JournalLine> $lines
     * @return list<array{string, int, int}>
     */
    private function flat(array $lines): array
    {
        return array_map(static fn (JournalLine $l) => [$l->accountCode, $l->debit->cents, $l->credit->cents], $lines);
    }
}
