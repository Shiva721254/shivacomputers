<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Domain\JournalEntry;
use ScBms\Domain\Money;
use ScBms\Domain\Period;

interface IJournalRepository
{
    /** Stores the entry under the given gapless number and returns its database id. */
    public function save(JournalEntry $entry, int $entryNumber): int;

    /** @return list<JournalEntry> */
    public function findInPeriod(int $companyId, Period $period): array;

    /** Debit minus credit over all accounts of one type, optionally within a period. */
    public function balanceByType(int $companyId, \ScBms\Domain\AccountType $type, ?Period $period = null): Money;

    /**
     * Debit minus credit per account with bookings between the dates (from = null: since the start).
     * @return list<array{code: string, name_nl: string, name_en: string, type: string, cents: int}>
     */
    public function accountBalances(int $companyId, ?\DateTimeImmutable $from, \DateTimeImmutable $to): array;

    /** @return list<array<string, mixed>> one row per journal line in the year, in booking order (for the accountant export) */
    public function journalLines(int $companyId, int $year): array;

    /** Debit minus credit for one account of one company. */
    public function balance(int $companyId, string $accountCode): Money;

    /** @return array<string, Money> account code => debit minus credit over all entries with this reference */
    public function balancesByReference(int $companyId, string $reference): array;
}
