<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use PHPUnit\Framework\TestCase;
use ScBms\Domain\FilingFrequency;

final class FilingFrequencyTest extends TestCase
{
    public function testQuarterAndDeadline(): void
    {
        $p = FilingFrequency::Quarterly->periodContaining(new DateTimeImmutable('2027-05-14'));
        self::assertSame('Q2 2027', $p->label());
        self::assertSame('2027-07-31', FilingFrequency::Quarterly->deadline($p)->format('Y-m-d'));
    }

    public function testMonthlyDeadlineIsEndOfNextMonth(): void
    {
        $p = FilingFrequency::Monthly->periodContaining(new DateTimeImmutable('2027-01-20'));
        self::assertSame('2027-02-28', FilingFrequency::Monthly->deadline($p)->format('Y-m-d'));
    }

    public function testYearlyFilerDeadline(): void
    {
        $p = FilingFrequency::Yearly->periodContaining(new DateTimeImmutable('2027-09-01'));
        self::assertSame('2027', $p->label());
        self::assertSame('2028-03-31', FilingFrequency::Yearly->deadline($p)->format('Y-m-d'));
    }
}
