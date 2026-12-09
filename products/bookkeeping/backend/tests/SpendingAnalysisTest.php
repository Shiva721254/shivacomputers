<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use PHPUnit\Framework\TestCase;
use ScBms\Bank\PayeeName;
use ScBms\Bank\Recurrence;
use ScBms\Bank\RecurrenceDetector;
use ScBms\Bank\SpendingAnalysis;

final class SpendingAnalysisTest extends TestCase
{
    public function testPayeeSpellingsShareOneKey(): void
    {
        self::assertSame('strato ag', PayeeName::key('STRATO AG', '', ''));
        self::assertSame('strato ag', PayeeName::key(' Strato  AG 12345 ', '', ''));
        self::assertSame('coolblue', PayeeName::key('Coolblue B.V.', '', ''));
        self::assertSame('NL91ABNA0417164300', PayeeName::key('', 'nl91 abna 0417 1643 00', ''));
        self::assertSame('apple pay albert', PayeeName::key('', '', 'Apple Pay Albert Heijn 1234'));
    }

    public function testMonthlyPaymentsWithSameAmountAreASubscription(): void
    {
        $found = (new RecurrenceDetector())->detect($this->payments(['2026-01-03' => 1399, '2026-02-03' => 1399, '2026-03-04' => 1399]));
        self::assertSame(Recurrence::Monthly, $found['rhythm'] ?? null);
        self::assertSame(1399, $found['typicalCents'] ?? null);
    }

    public function testYearlyAndSmallPriceChangeStillCount(): void
    {
        $found = (new RecurrenceDetector())->detect($this->payments(['2025-03-01' => 1000, '2026-03-02' => 1100]));
        self::assertSame(Recurrence::Yearly, $found['rhythm'] ?? null);
    }

    public function testIrregularOrDifferentAmountsAreNoSubscription(): void
    {
        $detector = new RecurrenceDetector();
        self::assertNull($detector->detect($this->payments(['2026-01-02' => 1240, '2026-01-09' => 5510, '2026-01-30' => 875])));
        self::assertNull($detector->detect($this->payments(['2026-01-02' => 1000, '2026-01-20' => 1000, '2026-03-30' => 1000])));
        self::assertNull($detector->detect($this->payments(['2026-01-02' => 1000])));
    }

    public function testAnalysisRanksPayeesAndClassifiesThem(): void
    {
        $lines = [
            $this->line('2026-01-05', -1399, 'Netflix'), $this->line('2026-02-05', -1399, 'NETFLIX'),
            $this->line('2026-03-05', -1399, 'Netflix'), $this->line('2026-02-10', -89900, 'Coolblue BV'),
            $this->line('2026-01-07', -2500, 'Shell'), $this->line('2026-02-22', -6100, 'Shell'),
            $this->line('2026-02-15', 121000, 'Klant BV'),
        ];
        $result = (new SpendingAnalysis())->analyse($lines, new DateTimeImmutable('2026-01-01'), new DateTimeImmutable('2026-03-31'));
        self::assertSame(['Coolblue BV', 'Shell', 'Netflix'], array_column($result['payees'], 'name'));
        self::assertSame(['one_off', 'repeat', 'subscription'], array_column($result['payees'], 'kind'));
        self::assertSame('2026-04-05', $result['payees'][2]['nextExpected']);
        self::assertTrue($result['payees'][2]['confirmed']);
        self::assertSame(['spentCents' => 102697, 'receivedCents' => 121000, 'payeeCount' => 3, 'paymentCount' => 6,
            'subscriptionCount' => 1, 'subscriptionMonthlyCents' => 1399, 'oneOffCount' => 1, 'oneOffCents' => 89900], $result['summary']);
    }

    /**
     * @param array<string, int> $byDate
     * @return list<array{date: DateTimeImmutable, cents: int}>
     */
    private function payments(array $byDate): array
    {
        $payments = [];
        foreach ($byDate as $date => $cents) {
            $payments[] = ['date' => new DateTimeImmutable($date), 'cents' => $cents];
        }
        return $payments;
    }

    /** @return array{booking_date: string, amount_cents: int, counterparty: string, iban: string, description: string} */
    private function line(string $date, int $cents, string $name): array
    {
        return ['booking_date' => $date, 'amount_cents' => $cents, 'counterparty' => $name, 'iban' => '', 'description' => ''];
    }
}
