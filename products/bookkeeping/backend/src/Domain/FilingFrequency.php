<?php

declare(strict_types=1);

namespace ScBms\Domain;

use DateTimeImmutable;

/**
 * How often a company files its btw-aangifte. All three are supported for every company.
 */
enum FilingFrequency: string
{
    case Monthly = 'monthly';
    case Quarterly = 'quarterly';
    case Yearly = 'yearly';

    /** The filing period that contains the given date. */
    public function periodContaining(DateTimeImmutable $date): Period
    {
        $year = (int) $date->format('Y');
        $month = (int) $date->format('n');

        return match ($this) {
            self::Monthly => Period::of($year, $month, $month),
            self::Quarterly => Period::of($year, intdiv($month - 1, 3) * 3 + 1, intdiv($month - 1, 3) * 3 + 3),
            self::Yearly => Period::of($year, 1, 12),
        };
    }

    /**
     * Last day to file and pay. Monthly and quarterly: end of the month after the period.
     * Yearly: 31 March of the following year (verify per company with the Belastingdienst letter).
     */
    public function deadline(Period $period): DateTimeImmutable
    {
        if ($this === self::Yearly) {
            return new DateTimeImmutable(sprintf('%d-03-31', $period->year + 1));
        }
        return $period->end()->modify('first day of next month')->modify('last day of this month');
    }
}
