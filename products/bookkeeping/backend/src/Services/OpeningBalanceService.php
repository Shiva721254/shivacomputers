<?php

declare(strict_types=1);

namespace ScBms\Services;

use DomainException;
use ScBms\Domain\Account;
use ScBms\Domain\ChartOfAccounts;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\Money;
use ScBms\Domain\OpeningBalance;
use ScBms\Models\Company;
use ScBms\Repositories\Interfaces\IAccountRepository;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IJournalRepository;
use ScBms\Services\Interfaces\IJournalService;

/**
 * The opening balance on the bookkeeping start date. Saving again books only the difference,
 * so earlier bookings are never changed and the audit trail shows every correction.
 */
final class OpeningBalanceService
{
    public function __construct(
        private readonly ICompanyRepository $companies,
        private readonly IAccountRepository $accounts,
        private readonly IJournalRepository $journal,
        private readonly IJournalService $posting,
    ) {
    }

    /** @return array<string, mixed> the balance-sheet accounts with their current opening amounts */
    public function show(int $companyId): array
    {
        $company = $this->company($companyId);
        $current = $this->journal->balancesByReference($companyId, OpeningBalance::REFERENCE);
        $equity = $current[ChartOfAccounts::EQUITY] ?? Money::zero();
        return [
            'date' => $company->bookkeepingStart->format('Y-m-d'),
            'posted' => $current !== [],
            'equityCents' => $equity->negate()->cents,
            'accounts' => array_map(fn (Account $a) => $this->row($a, $current), $this->balanceSheetAccounts($companyId)),
        ];
    }

    /**
     * @param array<string, Money> $amounts account code => amount (asset: value, liability: amount owed)
     * @return array<string, mixed> the new state, plus the entry number booked (null: nothing changed)
     */
    public function save(int $companyId, ?int $userId, array $amounts): array
    {
        $company = $this->company($companyId);
        $current = $this->journal->balancesByReference($companyId, OpeningBalance::REFERENCE);
        $lines = OpeningBalance::difference($amounts, $current, $this->types($companyId));
        $number = $lines === [] ? null : $this->posting->post($this->entry($company, $current, $lines), $userId);
        return ['entryNumber' => $number] + $this->show($companyId);
    }

    private function company(int $companyId): Company
    {
        return $this->companies->findById($companyId) ?? throw new DomainException('Company not found.');
    }

    /** @return list<Account> */
    private function balanceSheetAccounts(int $companyId): array
    {
        $all = $this->accounts->listForCompany($companyId);
        return array_values(array_filter($all, static fn (Account $a) => OpeningBalance::isBalanceSheetAccount($a->type)));
    }

    /** @return array<string, \ScBms\Domain\AccountType> */
    private function types(int $companyId): array
    {
        $types = [];
        foreach ($this->accounts->listForCompany($companyId) as $account) {
            $types[$account->code] = $account->type;
        }
        return $types;
    }

    /** @param array<string, Money> $current */
    private function row(Account $account, array $current): array
    {
        $amount = OpeningBalance::toDisplay($current[$account->code] ?? Money::zero(), $account->type);
        return ['code' => $account->code, 'nameNl' => $account->nameNl, 'nameEn' => $account->nameEn, 'type' => $account->type->value, 'amountCents' => $amount->cents];
    }

    /**
     * @param array<string, Money> $current
     * @param list<\ScBms\Domain\JournalLine> $lines
     */
    private function entry(Company $company, array $current, array $lines): JournalEntry
    {
        $description = $current === [] ? 'Openingsbalans' : 'Openingsbalans (correctie)';
        return new JournalEntry((int) $company->id, $company->bookkeepingStart, $description, $lines, OpeningBalance::REFERENCE);
    }
}
