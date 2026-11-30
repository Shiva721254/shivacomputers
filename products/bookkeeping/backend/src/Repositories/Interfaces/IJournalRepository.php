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

    /** Debit minus credit for one account of one company. */
    public function balance(int $companyId, string $accountCode): Money;
}
