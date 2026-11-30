<?php

declare(strict_types=1);

namespace ScBms\Tests;

use PHPUnit\Framework\TestCase;
use ScBms\Domain\Money;

final class MoneyTest extends TestCase
{
    public function testParsesDutchAndEnglishNotation(): void
    {
        self::assertSame(123456, Money::fromString('1234,56')->cents);
        self::assertSame(123450, Money::fromString('1234.5')->cents);
        self::assertSame(-50, Money::fromString('-0.50')->cents);
    }

    public function testVatRoundsHalfAwayFromZero(): void
    {
        self::assertSame(1050, Money::fromString('50.00')->percentage(2100)->cents);
        self::assertSame(11, Money::cents(50)->percentage(2100)->cents);   // 10.5 -> 11
        self::assertSame(-11, Money::cents(-50)->percentage(2100)->cents);
    }

    public function testWholeEurosDownAndFormat(): void
    {
        self::assertSame(12, Money::cents(1299)->wholeEurosDown());
        self::assertSame('-3.05', Money::cents(-305)->format());
    }
}
