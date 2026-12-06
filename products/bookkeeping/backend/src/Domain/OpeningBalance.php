<?php

declare(strict_types=1);

namespace ScBms\Domain;

use DomainException;

/**
 * Turns the balance-sheet amounts on the first bookkeeping day into one balanced entry.
 * Amounts are entered as the owner reads them: what an asset is worth, what a liability is owed.
 * Owner equity (0900) takes the difference, so the entry always balances.
 */
final class OpeningBalance
{
    public const REFERENCE = 'OPENING';

    /**
     * @param array<string, Money> $wanted account code => amount (asset: value, liability: amount owed)
     * @param array<string, Money> $current account code => debit minus credit already booked as opening balance
     * @param array<string, AccountType> $types account code => type
     * @return list<JournalLine> the lines that bring the listed accounts from $current to $wanted (empty: nothing to do)
     */
    public static function difference(array $wanted, array $current, array $types): array
    {
        $lines = [];
        $net = Money::zero();
        foreach (self::codes($wanted) as $code) {
            $delta = self::toDebit($wanted[$code] ?? Money::zero(), self::typeOf($code, $types))->subtract($current[$code] ?? Money::zero());
            $net = $net->add($delta);
            if (!$delta->isZero()) {
                $lines[] = self::line($code, $delta);
            }
        }
        return $lines === [] ? [] : [...$lines, ...self::equityLine($net)];
    }

    /** Debit minus credit, shown back in the owner's terms (asset: value, liability: amount owed). */
    public static function toDisplay(Money $debitMinusCredit, AccountType $type): Money
    {
        return $type === AccountType::Liability ? $debitMinusCredit->negate() : $debitMinusCredit;
    }

    public static function isBalanceSheetAccount(AccountType $type): bool
    {
        return $type === AccountType::Asset || $type === AccountType::Liability;
    }

    /**
     * Owner equity is never entered: it is the result. Accounts left out keep their opening amount.
     * @return list<string>
     */
    private static function codes(array $wanted): array
    {
        $codes = array_map('strval', array_keys($wanted));
        return array_values(array_filter($codes, static fn (string $c) => $c !== ChartOfAccounts::EQUITY));
    }

    /** @param array<string, AccountType> $types */
    private static function typeOf(string $code, array $types): AccountType
    {
        $type = $types[$code] ?? throw new DomainException("Unknown account {$code}.");
        if (!self::isBalanceSheetAccount($type)) {
            throw new DomainException("Account {$code} is not a balance-sheet account.");
        }
        return $type;
    }

    private static function toDebit(Money $amount, AccountType $type): Money
    {
        return $type === AccountType::Liability ? $amount->negate() : $amount;
    }

    private static function line(string $code, Money $debitMinusCredit): JournalLine
    {
        return $debitMinusCredit->isNegative()
            ? JournalLine::credit($code, $debitMinusCredit->abs())
            : JournalLine::debit($code, $debitMinusCredit);
    }

    /** @return list<JournalLine> */
    private static function equityLine(Money $net): array
    {
        return $net->isZero() ? [] : [self::line(ChartOfAccounts::EQUITY, $net->negate())];
    }
}
