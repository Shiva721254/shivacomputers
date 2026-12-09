<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Bank\BankAlerts;
use ScBms\Bank\CashflowForecast;
use ScBms\Bank\SpendingAnalysis;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Framework\ValidationException;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\IBankAlertDismissalRepository;
use ScBms\Repositories\Interfaces\IBankBalanceRepository;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Repositories\Interfaces\IJournalRepository;

/**
 * Looks ahead and warns, based on the whole bank history: alerts (new subscription, price increase,
 * a payment that did not arrive, an overdue customer invoice) and the 30/60/90-day cash-flow forecast.
 */
final class BankInsightService
{
    private const EARLIEST = '2000-01-01';
    private const LATEST = '2999-12-31';
    private const MAX_ALERT_KEY = 190;

    public function __construct(
        private readonly IBankTransactionRepository $transactions,
        private readonly IInvoiceRepository $invoices,
        private readonly IBankAlertDismissalRepository $dismissals,
        private readonly IBankBalanceRepository $balances,
        private readonly IJournalRepository $journal,
        private readonly IAuditLogRepository $audit,
    ) {
    }

    /** @return list<array<string, mixed>> the alerts the owner has not dismissed yet, newest first */
    public function alerts(int $companyId, DateTimeImmutable $today): array
    {
        [$payees, $dataUntil] = $this->history($companyId);
        $alerts = (new BankAlerts())->find($payees, $dataUntil, $this->openInvoices($companyId), $today);
        $dismissed = array_flip($this->dismissals->keys($companyId));
        return array_values(array_filter($alerts, static fn (array $a): bool => !isset($dismissed[$a['key']])));
    }

    public function dismissAlert(int $companyId, int $userId, string $alertKey): void
    {
        if ($alertKey === '' || strlen($alertKey) > self::MAX_ALERT_KEY) {
            throw new ValidationException(['key' => 'required']);
        }
        $this->dismissals->dismiss($companyId, $alertKey);
        $this->audit->record($companyId, $userId, 'bank.alert_dismissed', 'alert', $alertKey);
    }

    /** @return array<string, mixed> */
    public function forecast(int $companyId, DateTimeImmutable $today): array
    {
        [$payees, $dataUntil] = $this->history($companyId);
        $subscriptions = array_values(array_filter($payees, static fn (array $p): bool => $p['kind'] === 'subscription'
            && !BankAlerts::paymentIsOverdue($p, $dataUntil ?? $today)));
        $start = $this->startBalance($companyId);
        $forecast = (new CashflowForecast())->project($start['amountCents'], $today, $subscriptions, $this->openInvoices($companyId));
        return ['balanceSource' => $start['source'], 'balanceDate' => $start['date'], 'today' => $today->format('Y-m-d')] + $forecast;
    }

    /** @return array{0: list<array<string, mixed>>, 1: DateTimeImmutable|null} payees over all time, and the newest line's date */
    private function history(int $companyId): array
    {
        $lines = $this->transactions->listBetween($companyId, self::EARLIEST, self::LATEST);
        if ($lines === []) {
            return [[], null];
        }
        $first = new DateTimeImmutable((string) $lines[0]['booking_date']);
        $last = new DateTimeImmutable((string) $lines[count($lines) - 1]['booking_date']);
        return [(new SpendingAnalysis())->analyse($lines, $first, $last)['payees'], $last];
    }

    /** @return list<array<string, mixed>> customer invoices still waiting for payment */
    private function openInvoices(int $companyId): array
    {
        return array_values(array_filter($this->invoices->listForCompany($companyId), static fn (array $i): bool => $i['status'] === 'issued'));
    }

    /**
     * The newest statement closing balance; without one, the booked balance of the bank account (1100).
     *
     * @return array{amountCents: int, source: string, date: string|null}
     */
    private function startBalance(int $companyId): array
    {
        $statement = $this->balances->latest($companyId);
        if ($statement !== null) {
            return ['amountCents' => $statement['amountCents'], 'source' => 'statement', 'date' => $statement['date']];
        }
        return ['amountCents' => $this->journal->balance($companyId, C::BANK)->cents, 'source' => 'ledger', 'date' => null];
    }
}
