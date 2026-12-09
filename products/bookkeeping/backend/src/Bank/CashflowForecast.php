<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;

/**
 * Expected bank balance for the next 30, 60 and 90 days:
 * start balance + open customer invoices (on their due date, overdue ones today)
 * - every subscription payment that falls in the window (repeated by its rhythm, at its latest price).
 *
 * Example: balance 1,000; Netflix 13.99 monthly next on the 3rd; invoice 2,500 due in 20 days
 * -> after 30 days: 1,000 + 2,500 - 13.99 = 3,486.01.
 */
final class CashflowForecast
{
    public const HORIZONS = [30, 60, 90];
    private const WEEKS = 13;

    /**
     * @param list<array<string, mixed>> $subscriptions payees of kind "subscription"
     * @param list<array<string, mixed>> $openInvoices invoice_number, customer, due_date, total_cents
     * @return array<string, mixed>
     */
    public function project(int $startCents, DateTimeImmutable $today, array $subscriptions, array $openInvoices): array
    {
        $end = $today->modify('+' . max(self::HORIZONS) . ' days');
        $items = array_merge($this->invoiceItems($openInvoices, $today), $this->subscriptionItems($subscriptions, $today, $end));
        $items = array_values(array_filter($items, static fn (array $i): bool => $i['date'] <= $end->format('Y-m-d')));
        usort($items, static fn (array $a, array $b): int => [$a['date'], $a['cents']] <=> [$b['date'], $b['cents']]);
        return [
            'startCents' => $startCents,
            'horizons' => array_map(fn (int $days): array => $this->horizon($days, $startCents, $today, $items), self::HORIZONS),
            'weekly' => $this->weekly($startCents, $today, $items),
            'lowest' => $this->lowest($startCents, $today, $items),
            'items' => $items,
        ];
    }

    /**
     * @param list<array<string, mixed>> $invoices
     * @return list<array{date: string, label: string, cents: int, type: string}>
     */
    private function invoiceItems(array $invoices, DateTimeImmutable $today): array
    {
        return array_map(static function (array $i) use ($today): array {
            $due = new DateTimeImmutable((string) $i['due_date']);
            $type = $due < $today ? 'overdue_invoice' : 'invoice';
            $date = max($due, $today)->format('Y-m-d');
            return ['date' => $date, 'label' => "{$i['invoice_number']} {$i['customer']}", 'cents' => (int) $i['total_cents'], 'type' => $type];
        }, $invoices);
    }

    /**
     * @param list<array<string, mixed>> $subscriptions
     * @return list<array{date: string, label: string, cents: int, type: string}>
     */
    private function subscriptionItems(array $subscriptions, DateTimeImmutable $today, DateTimeImmutable $end): array
    {
        $items = [];
        foreach ($subscriptions as $s) {
            $rhythm = Recurrence::from((string) $s['rhythm']);
            $date = new DateTimeImmutable((string) $s['nextExpected']);
            for (; $date <= $end; $date = $rhythm->nextAfter($date)) {
                if ($date >= $today) {
                    $items[] = ['date' => $date->format('Y-m-d'), 'label' => (string) $s['name'], 'cents' => -(int) ($s['lastCents'] ?? $s['typicalCents']), 'type' => 'subscription'];
                }
            }
        }
        return $items;
    }

    /**
     * @param list<array{date: string, label: string, cents: int, type: string}> $items
     * @return array{days: int, inCents: int, outCents: int, endCents: int}
     */
    private function horizon(int $days, int $startCents, DateTimeImmutable $today, array $items): array
    {
        $until = $today->modify("+{$days} days")->format('Y-m-d');
        $amounts = array_column(array_filter($items, static fn (array $i): bool => $i['date'] <= $until), 'cents');
        $in = array_sum(array_filter($amounts, static fn (int $c): bool => $c > 0));
        $out = -array_sum(array_filter($amounts, static fn (int $c): bool => $c < 0));
        return ['days' => $days, 'inCents' => $in, 'outCents' => $out, 'endCents' => $startCents + $in - $out];
    }

    /**
     * @param list<array{date: string, label: string, cents: int, type: string}> $items
     * @return list<array{date: string, balanceCents: int}> balance at the end of each week
     */
    private function weekly(int $startCents, DateTimeImmutable $today, array $items): array
    {
        $points = [['date' => $today->format('Y-m-d'), 'balanceCents' => $startCents]];
        for ($week = 1; $week <= self::WEEKS; $week++) {
            $until = $today->modify('+' . ($week * 7) . ' days')->format('Y-m-d');
            $points[] = ['date' => $until, 'balanceCents' => $startCents + $this->sumUntil($items, $until)];
        }
        return $points;
    }

    /**
     * @param list<array{date: string, label: string, cents: int, type: string}> $items
     * @return array{date: string, balanceCents: int} the lowest balance reached and when
     */
    private function lowest(int $startCents, DateTimeImmutable $today, array $items): array
    {
        $lowest = ['date' => $today->format('Y-m-d'), 'balanceCents' => $startCents];
        $balance = $startCents;
        foreach ($items as $item) {
            $balance += $item['cents'];
            if ($balance < $lowest['balanceCents']) {
                $lowest = ['date' => $item['date'], 'balanceCents' => $balance];
            }
        }
        return $lowest;
    }

    /** @param list<array{date: string, label: string, cents: int, type: string}> $items */
    private function sumUntil(array $items, string $until): int
    {
        return array_sum(array_column(array_filter($items, static fn (array $i): bool => $i['date'] <= $until), 'cents'));
    }
}
