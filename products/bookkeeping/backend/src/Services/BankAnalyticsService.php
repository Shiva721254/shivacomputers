<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Bank\SpendingAnalysis;
use ScBms\Framework\ValidationException;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;

/** Spending analytics over the imported bank lines of one company, for a chosen period. */
final class BankAnalyticsService
{
    private const DATE_FORMAT = 'Y-m-d';
    private const EARLIEST = '2000-01-01';
    private const LATEST = '2999-12-31';

    public function __construct(private readonly IBankTransactionRepository $transactions)
    {
    }

    /**
     * Without $from the period starts at the first imported line; without $to it ends at the last one.
     * That keeps "times per month" honest when "all time" is chosen.
     *
     * @return array<string, mixed>
     */
    public function spending(int $companyId, string $from, string $to): array
    {
        $start = $from === '' ? null : $this->date($from, 'from');
        $end = $to === '' ? null : $this->date($to, 'to');
        if ($start !== null && $end !== null && $start > $end) {
            throw new ValidationException(['from' => 'period_reversed']);
        }
        $lines = $this->transactions->listBetween($companyId, $start?->format(self::DATE_FORMAT) ?? self::EARLIEST, $end?->format(self::DATE_FORMAT) ?? self::LATEST);
        $start ??= $this->lineDate($lines, 0);
        $end ??= $this->lineDate($lines, count($lines) - 1);
        $result = (new SpendingAnalysis())->analyse($lines, $start, $end);
        return ['from' => $start->format(self::DATE_FORMAT), 'to' => $end->format(self::DATE_FORMAT)] + $result;
    }

    /** @param list<array<string, mixed>> $lines */
    private function lineDate(array $lines, int $index): DateTimeImmutable
    {
        return new DateTimeImmutable(isset($lines[$index]) ? (string) $lines[$index]['booking_date'] : 'today');
    }

    private function date(string $value, string $field): DateTimeImmutable
    {
        $date = DateTimeImmutable::createFromFormat('!' . self::DATE_FORMAT, $value);
        if ($date === false || $date->format(self::DATE_FORMAT) !== $value) {
            throw new ValidationException([$field => 'invalid_date']);
        }
        return $date;
    }
}
