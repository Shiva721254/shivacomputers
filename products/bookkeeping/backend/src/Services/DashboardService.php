<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Domain\AccountType;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\Period;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Repositories\Interfaces\IJournalRepository;

/** The four numbers on the dashboard plus the next btw deadline. */
final class DashboardService
{
    public function __construct(
        private readonly ICompanyRepository $companies,
        private readonly IJournalRepository $journal,
        private readonly IInvoiceRepository $invoices,
    ) {
    }

    /** @return array<string, mixed> */
    public function summary(int $companyId, DateTimeImmutable $today): array
    {
        $year = Period::of((int) $today->format('Y'), 1, 12);
        $open = $this->invoices->openTotals($companyId);
        return [
            'bankCents' => $this->journal->balance($companyId, C::BANK)->cents,
            'receivableCents' => $this->journal->balance($companyId, C::RECEIVABLES)->cents,
            'openInvoices' => $open['count'],
            'vatToReserveCents' => $this->vatToReserve($companyId),
            'profitYearToDateCents' => $this->profit($companyId, $year),
            'nextVatDeadline' => $this->nextVatDeadline($companyId, $today),
        ];
    }

    private function vatToReserve(int $companyId): int
    {
        $owed = $this->journal->balance($companyId, C::VAT_PAYABLE)->cents + $this->journal->balance($companyId, C::VAT_SELF_ASSESSED)->cents;
        $reclaim = $this->journal->balance($companyId, C::VAT_RECLAIMABLE)->cents;
        return -$owed - $reclaim;
    }

    private function profit(int $companyId, Period $year): int
    {
        $revenue = $this->journal->balanceByType($companyId, AccountType::Revenue, $year)->cents;
        $expense = $this->journal->balanceByType($companyId, AccountType::Expense, $year)->cents;
        return -$revenue - $expense;
    }

    private function nextVatDeadline(int $companyId, DateTimeImmutable $today): string
    {
        $company = $this->companies->findById($companyId);
        $from = max($today, $company->bookkeepingStart);
        return $company->filingFrequency->deadline($company->filingFrequency->periodContaining($from))->format('Y-m-d');
    }
}
