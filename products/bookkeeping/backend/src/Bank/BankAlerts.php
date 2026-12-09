<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;

/**
 * Turns the payee analysis and the open invoices into alerts for the owner:
 * - new_subscription: a subscription that only just appeared (at most 3 payments, the last one recent);
 * - price_increase: the last payment of a subscription is higher than the one before it;
 * - missing_payment: a subscription's next payment is overdue by more than its grace days;
 * - overdue_invoice: a customer invoice past its due date that is still unpaid.
 *
 * "Recent" and "overdue" are measured against the newest imported bank line, not today, because
 * the bank data is only as fresh as the last statement the owner imported.
 */
final class BankAlerts
{
    private const RECENT_DAYS = 60;
    private const NEW_MAX_PAYMENTS = 3;
    private const PRICE_MIN_INCREASE_CENTS = 50;
    private const PRICE_MIN_INCREASE_PERMILLE = 20;

    /**
     * @param list<array<string, mixed>> $payees SpendingAnalysis payees over the whole history
     * @param list<array<string, mixed>> $openInvoices invoice_number, customer, due_date, total_cents
     * @return list<array{key: string, kind: string, date: string, payee: string, details: array<string, int|string>}>
     */
    public function find(array $payees, ?DateTimeImmutable $dataUntil, array $openInvoices, DateTimeImmutable $today): array
    {
        $alerts = $this->overdueInvoices($openInvoices, $today);
        if ($dataUntil !== null) {
            foreach (array_filter($payees, static fn (array $p): bool => $p['kind'] === 'subscription') as $subscription) {
                array_push($alerts, ...$this->subscriptionAlerts($subscription, $dataUntil));
            }
        }
        usort($alerts, static fn (array $a, array $b): int => strcmp($b['date'], $a['date']));
        return $alerts;
    }

    /**
     * @param array<string, mixed> $s
     * @return list<array{key: string, kind: string, date: string, payee: string, details: array<string, int|string>}>
     */
    private function subscriptionAlerts(array $s, DateTimeImmutable $dataUntil): array
    {
        $recentSince = $dataUntil->modify('-' . self::RECENT_DAYS . ' days')->format('Y-m-d');
        $alerts = [];
        if ($s['count'] <= self::NEW_MAX_PAYMENTS && $s['lastDate'] >= $recentSince) {
            $alerts[] = $this->alert('new_subscription', $s, (string) $s['firstDate'], ['rhythm' => $s['rhythm'], 'amountCents' => $s['typicalCents']]);
        }
        if ($this->isPriceIncrease($s['previousCents'], $s['lastCents']) && $s['lastDate'] >= $recentSince) {
            $alerts[] = $this->alert('price_increase', $s, (string) $s['lastDate'], ['fromCents' => $s['previousCents'], 'toCents' => $s['lastCents']]);
        }
        if (self::paymentIsOverdue($s, $dataUntil)) {
            $alerts[] = $this->alert('missing_payment', $s, (string) $s['nextExpected'], ['amountCents' => $s['typicalCents']]);
        }
        return $alerts;
    }

    private function isPriceIncrease(int $previous, int $last): bool
    {
        $increase = $last - $previous;
        return $increase >= self::PRICE_MIN_INCREASE_CENTS && $increase * 1000 >= $previous * self::PRICE_MIN_INCREASE_PERMILLE;
    }

    /**
     * True when the next payment of this subscription is later than its grace days allow:
     * it was probably cancelled, so the forecast leaves it out too.
     *
     * @param array<string, mixed> $s
     */
    public static function paymentIsOverdue(array $s, DateTimeImmutable $dataUntil): bool
    {
        $grace = Recurrence::from((string) $s['rhythm'])->graceDays();
        $latestOnTime = (new DateTimeImmutable((string) $s['nextExpected']))->modify("+{$grace} days");
        return $latestOnTime < $dataUntil;
    }

    /**
     * @param list<array<string, mixed>> $invoices
     * @return list<array{key: string, kind: string, date: string, payee: string, details: array<string, int|string>}>
     */
    private function overdueInvoices(array $invoices, DateTimeImmutable $today): array
    {
        $alerts = [];
        foreach ($invoices as $invoice) {
            $due = new DateTimeImmutable((string) $invoice['due_date']);
            if ($due < $today) {
                $alerts[] = [
                    'key' => "overdue_invoice:{$invoice['invoice_number']}", 'kind' => 'overdue_invoice', 'date' => $due->format('Y-m-d'),
                    'payee' => (string) $invoice['customer'],
                    'details' => ['invoiceNumber' => (string) $invoice['invoice_number'], 'amountCents' => (int) $invoice['total_cents'], 'daysOverdue' => (int) $due->diff($today)->days],
                ];
            }
        }
        return $alerts;
    }

    /**
     * @param array<string, mixed> $s
     * @param array<string, int|string> $details
     * @return array{key: string, kind: string, date: string, payee: string, details: array<string, int|string>}
     */
    private function alert(string $kind, array $s, string $date, array $details): array
    {
        return ['key' => "{$kind}:{$s['key']}:{$date}", 'kind' => $kind, 'date' => $date, 'payee' => (string) $s['name'], 'details' => $details];
    }
}
