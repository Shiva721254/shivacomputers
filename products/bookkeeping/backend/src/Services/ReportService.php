<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Domain\Money;
use ScBms\Reports\IncomeTaxEstimate;
use ScBms\Repositories\Interfaces\IJournalRepository;
use ScBms\Repositories\Interfaces\IWorkHoursRepository;
use ScBms\Rules\TaxYearRules;

/** Year-end figures: profit and loss, balance sheet and the income tax input. */
final class ReportService
{
    public function __construct(private readonly IJournalRepository $journal, private readonly IWorkHoursRepository $hours)
    {
    }

    /** @return array{year: int, revenue: list<array<string, mixed>>, expenses: list<array<string, mixed>>, revenueCents: int, expenseCents: int, profitCents: int} */
    public function profitAndLoss(int $companyId, int $year): array
    {
        $rows = $this->journal->accountBalances($companyId, new DateTimeImmutable("{$year}-01-01"), new DateTimeImmutable("{$year}-12-31"));
        $revenue = $this->ofType($rows, 'revenue', -1);
        $expenses = $this->ofType($rows, 'expense', 1);
        $revenueCents = array_sum(array_column($revenue, 'cents'));
        $expenseCents = array_sum(array_column($expenses, 'cents'));
        return [
            'year' => $year, 'revenue' => $revenue, 'expenses' => $expenses,
            'revenueCents' => $revenueCents, 'expenseCents' => $expenseCents, 'profitCents' => $revenueCents - $expenseCents,
        ];
    }

    /** Assets = liabilities + equity, where equity includes the result of the year so far. */
    public function balanceSheet(int $companyId, DateTimeImmutable $date): array
    {
        $rows = $this->journal->accountBalances($companyId, null, $date);
        $result = -array_sum(array_column(array_filter($rows, static fn (array $r): bool => in_array($r['type'], ['revenue', 'expense'], true)), 'cents'));
        $equity = $this->ofType($rows, 'equity', -1);
        $equity[] = ['code' => '', 'name_nl' => 'Resultaat', 'name_en' => 'Result', 'type' => 'equity', 'cents' => $result];
        $assets = $this->ofType($rows, 'asset', 1);
        $liabilities = $this->ofType($rows, 'liability', -1);
        return [
            'date' => $date->format('Y-m-d'), 'assets' => $assets, 'liabilities' => $liabilities, 'equity' => $equity,
            'assetsCents' => array_sum(array_column($assets, 'cents')),
            'liabilitiesAndEquityCents' => array_sum(array_column($liabilities, 'cents')) + array_sum(array_column($equity, 'cents')),
        ];
    }

    /** @return list<array<string, mixed>> */
    public function journal(int $companyId, int $year): array
    {
        return $this->journal->journalLines($companyId, $year);
    }

    /**
     * @param int|null $hours null = use the registered hours of that year
     * @return array<string, mixed>
     */
    public function incomeTax(int $companyId, int $year, ?int $hours, bool $starter): array
    {
        $hours ??= intdiv($this->hours->totalMinutes($companyId, $year), 60);
        $profit = Money::cents($this->profitAndLoss($companyId, $year)['profitCents']);
        return ['year' => $year, 'hours' => $hours] + (new IncomeTaxEstimate())->calculate($profit, TaxYearRules::forYear($year), $hours, $starter);
    }

    /**
     * Rows of one account type, signed so the normal side is positive.
     * @param list<array<string, mixed>> $rows
     * @return list<array<string, mixed>>
     */
    private function ofType(array $rows, string $type, int $sign): array
    {
        $matching = array_values(array_filter($rows, static fn (array $r): bool => $r['type'] === $type));
        return array_map(static fn (array $r): array => ['cents' => $sign * $r['cents']] + $r, $matching);
    }
}
