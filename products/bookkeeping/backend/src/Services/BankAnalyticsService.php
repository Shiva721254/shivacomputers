<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Bank\CategoryBreakdown;
use ScBms\Bank\CategoryGuesser;
use ScBms\Bank\SpendingAnalysis;
use ScBms\Bank\SpendingCategory;
use ScBms\Framework\ValidationException;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\IBankCategoryRuleRepository;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;

/** Spending analytics over the imported bank lines of one company, for a chosen period, with categories. */
final class BankAnalyticsService
{
    private const DATE_FORMAT = 'Y-m-d';
    private const EARLIEST = '2000-01-01';
    private const LATEST = '2999-12-31';
    private const MAX_PAYEE_KEY = 140;

    public function __construct(
        private readonly IBankTransactionRepository $transactions,
        private readonly IBankCategoryRuleRepository $rules,
        private readonly IAuditLogRepository $audit,
    ) {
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
        return ['from' => $start->format(self::DATE_FORMAT), 'to' => $end->format(self::DATE_FORMAT)] + $this->analyse($companyId, $lines, $start, $end);
    }

    /** Remembers the owner's category for a payee; it applies to all past and future payments to that payee. */
    public function setCategory(int $companyId, int $userId, string $payeeKey, string $category): void
    {
        $key = trim($payeeKey);
        if ($key === '' || mb_strlen($key) > self::MAX_PAYEE_KEY) {
            throw new ValidationException(['payeeKey' => 'required']);
        }
        if (SpendingCategory::tryFrom($category) === null) {
            throw new ValidationException(['category' => 'invalid_choice']);
        }
        $this->rules->save($companyId, $key, $category);
        $this->audit->record($companyId, $userId, 'bank.category_set', 'payee', $key, ['category' => $category]);
    }

    /**
     * @param list<array<string, mixed>> $lines
     * @return array<string, mixed>
     */
    private function analyse(int $companyId, array $lines, DateTimeImmutable $start, DateTimeImmutable $end): array
    {
        $analysis = new SpendingAnalysis();
        $result = $analysis->analyse($lines, $start, $end);
        $result['payees'] = $this->withCategories($result['payees'], $this->rules->forCompany($companyId));
        $categoryOfPayee = array_column($result['payees'], 'category', 'key');
        $breakdown = (new CategoryBreakdown())->build($analysis->groupOutgoing($lines), $categoryOfPayee, $start, $end);
        return $result + ['categoryTrend' => $breakdown];
    }

    /**
     * @param list<array<string, mixed>> $payees
     * @param array<string, string> $rules
     * @return list<array<string, mixed>> payees with category and categorySource (rule / guess / none)
     */
    private function withCategories(array $payees, array $rules): array
    {
        $guesser = new CategoryGuesser();
        return array_map(static function (array $p) use ($rules, $guesser): array {
            if (isset($rules[$p['key']])) {
                return $p + ['category' => $rules[$p['key']], 'categorySource' => 'rule'];
            }
            $guess = $guesser->guess($p['key']);
            return $p + ['category' => ($guess ?? SpendingCategory::Uncategorised)->value, 'categorySource' => $guess === null ? 'none' : 'guess'];
        }, $payees);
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
