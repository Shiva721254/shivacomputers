<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;

/**
 * Decides whether a payee's payments form a subscription: a steady rhythm (weekly, monthly,
 * quarterly or yearly) with a similar amount each time.
 *
 * Example: Netflix on 3 Jan, 3 Feb, 4 Mar for 13.99 each -> monthly, 13.99.
 * Albert Heijn on 2 Jan, 9 Jan, 30 Jan for 12.40, 55.10, 8.75 -> no subscription (amounts differ).
 */
final class RecurrenceDetector
{
    /** Share of gaps and amounts that must fit, in percent: one late or odd payment is tolerated. */
    private const MIN_FIT_PERCENT = 75;
    private const AMOUNT_TOLERANCE_PERCENT = 20;
    private const AMOUNT_TOLERANCE_MIN_CENTS = 200;

    /**
     * @param list<array{date: DateTimeImmutable, cents: int}> $payments oldest first, cents positive
     * @return array{rhythm: Recurrence, typicalCents: int}|null
     */
    public function detect(array $payments): ?array
    {
        if (count($payments) < 2) {
            return null;
        }
        $rhythm = $this->rhythm($this->gaps($payments));
        $typical = self::median(array_column($payments, 'cents'));
        if ($rhythm === null || !$this->amountsAreSimilar(array_column($payments, 'cents'), $typical)) {
            return null;
        }
        return ['rhythm' => $rhythm, 'typicalCents' => $typical];
    }

    /**
     * @param list<array{date: DateTimeImmutable, cents: int}> $payments
     * @return list<int> days between each payment and the next
     */
    private function gaps(array $payments): array
    {
        $gaps = [];
        for ($i = 1, $n = count($payments); $i < $n; $i++) {
            $gaps[] = (int) $payments[$i - 1]['date']->diff($payments[$i]['date'])->days;
        }
        return $gaps;
    }

    /** @param list<int> $gaps */
    private function rhythm(array $gaps): ?Recurrence
    {
        $rhythm = Recurrence::forGap(self::median($gaps));
        if ($rhythm === null) {
            return null;
        }
        $fitting = array_filter($gaps, static fn (int $g): bool => Recurrence::forGap($g) === $rhythm);
        return self::isMostOf(count($fitting), count($gaps)) ? $rhythm : null;
    }

    /** @param list<int> $amounts */
    private function amountsAreSimilar(array $amounts, int $typical): bool
    {
        $tolerance = max(self::AMOUNT_TOLERANCE_MIN_CENTS, intdiv($typical * self::AMOUNT_TOLERANCE_PERCENT, 100));
        $similar = array_filter($amounts, static fn (int $a): bool => abs($a - $typical) <= $tolerance);
        return self::isMostOf(count($similar), count($amounts));
    }

    private static function isMostOf(int $part, int $whole): bool
    {
        return $part * 100 >= $whole * self::MIN_FIT_PERCENT;
    }

    /** @param list<int> $values */
    private static function median(array $values): int
    {
        sort($values);
        $middle = intdiv(count($values), 2);
        if (count($values) % 2 === 1) {
            return $values[$middle];
        }
        return intdiv($values[$middle - 1] + $values[$middle], 2);
    }
}
