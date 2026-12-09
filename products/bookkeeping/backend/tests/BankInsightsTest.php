<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use PHPUnit\Framework\TestCase;
use ScBms\Bank\BankAlerts;
use ScBms\Bank\Camt053Parser;
use ScBms\Bank\CashflowForecast;
use ScBms\Bank\CategoryBreakdown;
use ScBms\Bank\CategoryGuesser;
use ScBms\Bank\SpendingCategory;

final class BankInsightsTest extends TestCase
{
    public function testGuessesWellKnownPayeesOnWholeWordsOnly(): void
    {
        $guesser = new CategoryGuesser();
        self::assertSame(SpendingCategory::SoftwareHosting, $guesser->guess('strato ag'));
        self::assertSame(SpendingCategory::TelecomInternet, $guesser->guess('kpn'));
        self::assertSame(SpendingCategory::FoodGroceries, $guesser->guess('albert heijn almere'));
        self::assertSame(SpendingCategory::BankFees, $guesser->guess('ing bank'));
        self::assertNull($guesser->guess('booking com'));
        self::assertNull($guesser->guess('klant'));
    }

    public function testBreakdownGivesTotalsAndAMonthlySeriesPerCategory(): void
    {
        $lines = [
            'netflix' => [$this->line('2026-01-05', -1399), $this->line('2026-02-05', -1399)],
            'shell' => [$this->line('2026-02-10', -5000)],
            'spotify' => [$this->line('2026-03-01', -1099)],
        ];
        $categories = ['netflix' => 'media_entertainment', 'shell' => 'vehicle_travel', 'spotify' => 'media_entertainment'];
        $result = (new CategoryBreakdown())->build($lines, $categories, new DateTimeImmutable('2026-01-15'), new DateTimeImmutable('2026-03-31'));
        self::assertSame(['2026-01', '2026-02', '2026-03'], $result['months']);
        self::assertSame(['category' => 'vehicle_travel', 'totalCents' => 5000, 'payeeCount' => 1, 'months' => [0, 5000, 0]], $result['categories'][0]);
        self::assertSame([1399, 1399, 1099], $result['categories'][1]['months']);
        self::assertSame(2, $result['categories'][1]['payeeCount']);
    }

    public function testAlertsForNewSubscriptionPriceIncreaseMissingPaymentAndOverdueInvoice(): void
    {
        $payees = [
            $this->subscription('netflix', 3, '2026-03-05', 1399, 1599, '2026-04-05'),
            $this->subscription('strato', 12, '2026-01-01', 1210, 1210, '2026-02-01'),
        ];
        $invoices = [
            ['invoice_number' => '2026-0001', 'customer' => 'Klant BV', 'due_date' => '2026-03-01', 'total_cents' => 12100],
            ['invoice_number' => '2026-0002', 'customer' => 'Klant BV', 'due_date' => '2026-05-01', 'total_cents' => 5000],
        ];
        $alerts = (new BankAlerts())->find($payees, new DateTimeImmutable('2026-03-20'), $invoices, new DateTimeImmutable('2026-03-25'));
        $kinds = array_map(static fn (array $a): string => "{$a['kind']}:{$a['payee']}", $alerts);
        sort($kinds);
        self::assertSame(['missing_payment:strato', 'new_subscription:netflix', 'overdue_invoice:Klant BV', 'price_increase:netflix'], $kinds);
        $price = current(array_filter($alerts, static fn (array $a): bool => $a['kind'] === 'price_increase'));
        self::assertSame(['fromCents' => 1399, 'toCents' => 1599], $price['details']);
        self::assertSame('price_increase:netflix:2026-03-05', $price['key']);
    }

    public function testNoAlertsForAnEstablishedSubscriptionPaidOnTime(): void
    {
        $payees = [$this->subscription('strato', 12, '2026-03-01', 1210, 1210, '2026-04-01')];
        self::assertSame([], (new BankAlerts())->find($payees, new DateTimeImmutable('2026-03-20'), [], new DateTimeImmutable('2026-03-25')));
    }

    public function testASubscriptionPastItsGraceDaysCountsAsStopped(): void
    {
        $strato = $this->subscription('strato', 5, '2026-01-01', 1210, 1210, '2026-02-01');
        self::assertFalse(BankAlerts::paymentIsOverdue($strato, new DateTimeImmutable('2026-02-08')));
        self::assertTrue(BankAlerts::paymentIsOverdue($strato, new DateTimeImmutable('2026-02-09')));
    }

    public function testForecastUsesTheLatestPrice(): void
    {
        $netflix = $this->subscription('netflix', 5, '2026-03-05', 1399, 1599, '2026-04-05');
        $result = (new CashflowForecast())->project(0, new DateTimeImmutable('2026-04-01'), [$netflix], []);
        self::assertSame(-1599, $result['items'][0]['cents']);
    }

    public function testForecastAddsInvoicesAndRepeatsSubscriptions(): void
    {
        $subscriptions = [$this->subscription('netflix', 5, '2026-03-05', 1399, 1399, '2026-04-05')];
        $invoices = [
            ['invoice_number' => '2026-0001', 'customer' => 'Klant BV', 'due_date' => '2026-03-01', 'total_cents' => 12100],
            ['invoice_number' => '2026-0002', 'customer' => 'Klant BV', 'due_date' => '2026-05-20', 'total_cents' => 50000],
        ];
        $result = (new CashflowForecast())->project(100000, new DateTimeImmutable('2026-04-01'), $subscriptions, $invoices);
        self::assertSame(['days' => 30, 'inCents' => 12100, 'outCents' => 1399, 'endCents' => 110701], $result['horizons'][0]);
        self::assertSame(['days' => 90, 'inCents' => 62100, 'outCents' => 4197, 'endCents' => 157903], $result['horizons'][2]);
        self::assertSame('overdue_invoice', $result['items'][0]['type']);
        self::assertSame('2026-04-01', $result['items'][0]['date']);
        self::assertCount(14, $result['weekly']);
        self::assertSame(100000, $result['lowest']['balanceCents']);
    }

    public function testReadsTheNewestClosingBalance(): void
    {
        $balance = (new Camt053Parser())->closingBalance((string) file_get_contents(__DIR__ . '/fixtures/camt053-sample.xml'));
        self::assertSame('2027-02-28', $balance['date']->format('Y-m-d'));
        self::assertSame(107100, $balance['amount']->cents);
        self::assertNull((new Camt053Parser())->closingBalance('<Document><Stmt/></Document>'));
    }

    /** @return array<string, mixed> */
    private function line(string $date, int $cents): array
    {
        return ['booking_date' => $date, 'amount_cents' => $cents];
    }

    /** @return array<string, mixed> */
    private function subscription(string $key, int $count, string $lastDate, int $previous, int $last, string $next): array
    {
        return [
            'key' => $key, 'name' => $key, 'kind' => 'subscription', 'rhythm' => 'monthly', 'count' => $count,
            'firstDate' => '2025-01-01', 'lastDate' => $lastDate, 'typicalCents' => $previous,
            'previousCents' => $previous, 'lastCents' => $last, 'nextExpected' => $next,
        ];
    }
}
