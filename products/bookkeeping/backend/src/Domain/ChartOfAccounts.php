<?php

declare(strict_types=1);

namespace ScBms\Domain;

use InvalidArgumentException;

/**
 * Default chart of accounts for a Dutch eenmanszaak, loosely following the RGS structure.
 * Every company starts with this set and may add its own revenue and cost accounts.
 */
final class ChartOfAccounts
{
    public const BANK = '1100';
    public const RECEIVABLES = '1300';
    public const VAT_RECLAIMABLE = '1510';
    public const PAYABLES = '1600';
    public const VAT_PAYABLE = '1520';
    public const VAT_SELF_ASSESSED = '1530';
    public const VAT_SETTLEMENT = '1540';
    public const EQUITY = '0900';
    public const PRIVATE_DEPOSITS = '0910';
    public const PRIVATE_WITHDRAWALS = '0920';
    public const REVENUE_DEFAULT = '8000';
    public const EXPENSE_DEFAULT = '4000';

    private const DEFAULT_ACCOUNTS = [
        [self::EQUITY, 'Eigen vermogen', 'Owner equity', AccountType::Equity],
        [self::PRIVATE_DEPOSITS, 'Privéstortingen', 'Owner deposits', AccountType::Equity],
        [self::PRIVATE_WITHDRAWALS, 'Privéopnames', 'Owner withdrawals', AccountType::Equity],
        ['0200', 'Inventaris', 'Equipment', AccountType::Asset],
        [self::BANK, 'Bank', 'Bank', AccountType::Asset],
        [self::RECEIVABLES, 'Debiteuren', 'Receivables', AccountType::Asset],
        [self::VAT_RECLAIMABLE, 'Te vorderen btw', 'VAT reclaimable', AccountType::Asset],
        [self::VAT_PAYABLE, 'Af te dragen btw', 'VAT payable', AccountType::Liability],
        [self::VAT_SELF_ASSESSED, 'Btw verlegd verschuldigd', 'Reverse-charge VAT owed', AccountType::Liability],
        [self::VAT_SETTLEMENT, 'Btw-rekening courant', 'VAT settlement', AccountType::Liability],
        [self::PAYABLES, 'Crediteuren', 'Payables', AccountType::Liability],
        [self::EXPENSE_DEFAULT, 'Algemene kosten', 'General costs', AccountType::Expense],
        ['4100', 'Hosting en software', 'Hosting and software', AccountType::Expense],
        ['4200', 'Kleine hardware', 'Small hardware', AccountType::Expense],
        ['4300', 'Telefoon en internet', 'Phone and internet', AccountType::Expense],
        ['4400', 'Reiskosten', 'Travel costs', AccountType::Expense],
        ['4900', 'Afschrijvingen', 'Depreciation', AccountType::Expense],
        [self::REVENUE_DEFAULT, 'Omzet', 'Revenue', AccountType::Revenue],
        ['8010', 'Omzet EU verlegd', 'Revenue EU reverse charge', AccountType::Revenue],
    ];

    /** @var array<string, Account> */
    private array $accounts = [];

    public static function dutchDefault(): self
    {
        $chart = new self();
        foreach (self::DEFAULT_ACCOUNTS as [$code, $nameNl, $nameEn, $type]) {
            $chart->add(new Account($code, $nameNl, $nameEn, $type));
        }
        return $chart;
    }

    public function add(Account $account): void
    {
        if (isset($this->accounts[$account->code])) {
            throw new InvalidArgumentException("Account {$account->code} already exists.");
        }
        $this->accounts[$account->code] = $account;
    }

    public function get(string $code): Account
    {
        return $this->accounts[$code] ?? throw new InvalidArgumentException("Unknown account {$code}.");
    }

    /** @return list<Account> */
    public function all(): array
    {
        return array_values($this->accounts);
    }

    public function has(string $code): bool
    {
        return isset($this->accounts[$code]);
    }
}
