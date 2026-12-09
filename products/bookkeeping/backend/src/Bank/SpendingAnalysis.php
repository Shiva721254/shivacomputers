<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;

/**
 * Spending insight from bank lines: who gets the most money, which payments are subscriptions,
 * which are one-off, and how often each payee is paid. Pure calculation, no database.
 */
final class SpendingAnalysis
{
    private const DAYS_PER_MONTH = 30.44;
    /** Two payments in a rhythm are a hint; three or more are a confirmed pattern. */
    private const CONFIRMED_AFTER = 3;

    public function __construct(private readonly RecurrenceDetector $detector = new RecurrenceDetector())
    {
    }

    /**
     * @param list<array{booking_date: string, amount_cents: int|string, counterparty: string, iban: string, description: string}> $lines
     * @return array{summary: array<string, int|float>, payees: list<array<string, mixed>>}
     */
    public function analyse(array $lines, DateTimeImmutable $from, DateTimeImmutable $to): array
    {
        $months = max(1.0, ((int) $from->diff($to)->days + 1) / self::DAYS_PER_MONTH);
        $groups = $this->groupOutgoing($lines);
        $payees = array_map(fn (int|string $key, array $group): array => ['key' => (string) $key] + $this->payee($group, $months), array_keys($groups), $groups);
        usort($payees, static fn (array $a, array $b): int => $b['totalCents'] <=> $a['totalCents']);
        return ['summary' => $this->summary($lines, $payees), 'payees' => $payees];
    }

    /**
     * @param list<array<string, mixed>> $lines
     * @return array<string, list<array<string, mixed>>> payee key => its outgoing lines, oldest first
     */
    public function groupOutgoing(array $lines): array
    {
        usort($lines, static fn (array $a, array $b): int => strcmp((string) $a['booking_date'], (string) $b['booking_date']));
        $groups = [];
        foreach ($lines as $line) {
            if ((int) $line['amount_cents'] < 0) {
                $groups[PayeeName::key((string) $line['counterparty'], (string) $line['iban'], (string) $line['description'])][] = $line;
            }
        }
        return $groups;
    }

    /**
     * @param list<array<string, mixed>> $lines one payee, oldest first
     * @return array<string, mixed>
     */
    private function payee(array $lines, float $months): array
    {
        $payments = array_map(static fn (array $l): array => [
            'date' => new DateTimeImmutable((string) $l['booking_date']), 'cents' => -(int) $l['amount_cents'],
        ], $lines);
        $total = array_sum(array_column($payments, 'cents'));
        $last = $lines[count($lines) - 1];
        return [
            'name' => $this->displayName($last), 'iban' => (string) $last['iban'],
            'totalCents' => $total, 'count' => count($payments), 'averageCents' => intdiv($total, count($payments)),
            'perMonth' => round(count($payments) / $months, 1),
            'firstDate' => (string) $lines[0]['booking_date'], 'lastDate' => (string) $last['booking_date'],
        ] + $this->pattern($payments);
    }

    /** @param array<string, mixed> $line */
    private function displayName(array $line): string
    {
        foreach (['counterparty', 'iban', 'description'] as $field) {
            if (trim((string) $line[$field]) !== '') {
                return mb_substr(trim((string) $line[$field]), 0, 60);
            }
        }
        return '?';
    }

    /**
     * @param list<array{date: DateTimeImmutable, cents: int}> $payments
     * @return array<string, mixed> kind (subscription / repeat / one_off) and, for subscriptions, the rhythm
     */
    private function pattern(array $payments): array
    {
        $found = $this->detector->detect($payments);
        if ($found === null) {
            return ['kind' => count($payments) === 1 ? 'one_off' : 'repeat'];
        }
        $rhythm = $found['rhythm'];
        return [
            'kind' => 'subscription', 'rhythm' => $rhythm->value, 'typicalCents' => $found['typicalCents'],
            'monthlyCostCents' => intdiv($found['typicalCents'] * $rhythm->perMonthMilli(), 1000),
            'nextExpected' => $rhythm->nextAfter($payments[count($payments) - 1]['date'])->format('Y-m-d'),
            'confirmed' => count($payments) >= self::CONFIRMED_AFTER,
            'lastCents' => $payments[count($payments) - 1]['cents'], 'previousCents' => $payments[count($payments) - 2]['cents'],
        ];
    }

    /**
     * @param list<array<string, mixed>> $lines
     * @param list<array<string, mixed>> $payees
     * @return array<string, int|float>
     */
    private function summary(array $lines, array $payees): array
    {
        $amounts = array_map(static fn (array $l): int => (int) $l['amount_cents'], $lines);
        $subscriptions = array_filter($payees, static fn (array $p): bool => $p['kind'] === 'subscription');
        $oneOffs = array_filter($payees, static fn (array $p): bool => $p['kind'] === 'one_off');
        return [
            'spentCents' => -array_sum(array_filter($amounts, static fn (int $a): bool => $a < 0)),
            'receivedCents' => array_sum(array_filter($amounts, static fn (int $a): bool => $a > 0)),
            'payeeCount' => count($payees), 'paymentCount' => array_sum(array_column($payees, 'count')),
            'subscriptionCount' => count($subscriptions),
            'subscriptionMonthlyCents' => array_sum(array_column($subscriptions, 'monthlyCostCents')),
            'oneOffCount' => count($oneOffs), 'oneOffCents' => array_sum(array_column($oneOffs, 'totalCents')),
        ];
    }
}
