<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;

/**
 * Money out per category, in total and per calendar month, for the trend charts.
 *
 * Example: Netflix (media) 13.99 in Jan and Feb, Shell (travel) 50.00 in Feb
 * -> media: Jan 13.99, Feb 13.99; travel: Jan 0, Feb 50.00.
 */
final class CategoryBreakdown
{
    /**
     * @param array<string, list<array<string, mixed>>> $linesByPayee payee key => outgoing lines
     * @param array<string, string> $categoryOfPayee payee key => category value
     * @return array{months: list<string>, categories: list<array{category: string, totalCents: int, payeeCount: int, months: list<int>}>}
     */
    public function build(array $linesByPayee, array $categoryOfPayee, DateTimeImmutable $from, DateTimeImmutable $to): array
    {
        $months = $this->months($from, $to);
        $totals = [];
        foreach ($linesByPayee as $key => $lines) {
            $category = $categoryOfPayee[(string) $key] ?? SpendingCategory::Uncategorised->value;
            $totals[$category] ??= ['category' => $category, 'totalCents' => 0, 'payeeCount' => 0, 'months' => array_fill_keys($months, 0)];
            $totals[$category] = $this->add($totals[$category], $lines);
        }
        $categories = array_map(static fn (array $c): array => array_merge($c, ['months' => array_values($c['months'])]), array_values($totals));
        usort($categories, static fn (array $a, array $b): int => $b['totalCents'] <=> $a['totalCents']);
        return ['months' => $months, 'categories' => $categories];
    }

    /**
     * @param array{category: string, totalCents: int, payeeCount: int, months: array<string, int>} $row
     * @param list<array<string, mixed>> $lines
     * @return array{category: string, totalCents: int, payeeCount: int, months: array<string, int>}
     */
    private function add(array $row, array $lines): array
    {
        $row['payeeCount']++;
        foreach ($lines as $line) {
            $cents = -(int) $line['amount_cents'];
            $month = substr((string) $line['booking_date'], 0, 7);
            $row['totalCents'] += $cents;
            if (isset($row['months'][$month])) {
                $row['months'][$month] += $cents;
            }
        }
        return $row;
    }

    /** @return list<string> every "YYYY-MM" from $from to $to */
    private function months(DateTimeImmutable $from, DateTimeImmutable $to): array
    {
        $months = [];
        $cursor = $from->modify('first day of this month');
        while ($cursor <= $to) {
            $months[] = $cursor->format('Y-m');
            $cursor = $cursor->modify('+1 month');
        }
        return $months;
    }
}
