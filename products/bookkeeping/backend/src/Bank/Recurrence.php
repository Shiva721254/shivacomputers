<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;

/** How often a payment comes back, with the day ranges that count as that rhythm. */
enum Recurrence: string
{
    case Weekly = 'weekly';
    case Monthly = 'monthly';
    case Quarterly = 'quarterly';
    case Yearly = 'yearly';

    /** @return array{0: int, 1: int} shortest and longest gap in days that still fits */
    public function dayRange(): array
    {
        return match ($this) {
            self::Weekly => [5, 9],
            self::Monthly => [25, 36],
            self::Quarterly => [80, 100],
            self::Yearly => [345, 385],
        };
    }

    /** Multiplier to express one payment as a cost per month, in thousandths. */
    public function perMonthMilli(): int
    {
        return match ($this) {
            self::Weekly => 4333,
            self::Monthly => 1000,
            self::Quarterly => 333,
            self::Yearly => 83,
        };
    }

    /** Days a payment may be late before it counts as "did not arrive". */
    public function graceDays(): int
    {
        return match ($this) {
            self::Weekly => 3,
            self::Monthly => 7,
            self::Quarterly => 14,
            self::Yearly => 30,
        };
    }

    public function nextAfter(DateTimeImmutable $date): DateTimeImmutable
    {
        return $date->modify(match ($this) {
            self::Weekly => '+1 week',
            self::Monthly => '+1 month',
            self::Quarterly => '+3 months',
            self::Yearly => '+1 year',
        });
    }

    public static function forGap(int $days): ?self
    {
        foreach (self::cases() as $rhythm) {
            [$min, $max] = $rhythm->dayRange();
            if ($days >= $min && $days <= $max) {
                return $rhythm;
            }
        }
        return null;
    }
}
