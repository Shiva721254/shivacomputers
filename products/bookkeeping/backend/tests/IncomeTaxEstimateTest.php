<?php

declare(strict_types=1);

namespace ScBms\Tests;

use PHPUnit\Framework\TestCase;
use ScBms\Domain\Money;
use ScBms\Reports\IncomeTaxEstimate;
use ScBms\Rules\TaxYearRules;

final class IncomeTaxEstimateTest extends TestCase
{
    public function testDeductionThenMkbWinstvrijstelling(): void
    {
        $result = (new IncomeTaxEstimate())->calculate(Money::cents(3000000), TaxYearRules::forYear(2027), 1300, false);
        self::assertSame(90000, $result['ondernemersaftrekCents']);
        self::assertSame(369570, $result['mkbWinstvrijstellingCents']);
        self::assertSame(3000000 - 90000 - 369570, $result['taxableProfitCents']);
    }

    public function testNoDeductionWithoutUrencriterium(): void
    {
        $result = (new IncomeTaxEstimate())->calculate(Money::cents(3000000), TaxYearRules::forYear(2027), 800, false);
        self::assertFalse($result['urencriteriumMet']);
        self::assertSame(0, $result['ondernemersaftrekCents']);
        self::assertSame(381000, $result['mkbWinstvrijstellingCents']);
    }

    public function testLossKeepsMkbAtZero(): void
    {
        $result = (new IncomeTaxEstimate())->calculate(Money::cents(-50000), TaxYearRules::forYear(2027), 1300, false);
        self::assertSame(0, $result['ondernemersaftrekCents']);
        self::assertSame(-50000, $result['taxableProfitCents']);
    }
}
