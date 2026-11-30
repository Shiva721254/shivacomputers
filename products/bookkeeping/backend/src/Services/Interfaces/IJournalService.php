<?php

declare(strict_types=1);

namespace ScBms\Services\Interfaces;

use ScBms\Domain\JournalEntry;
use ScBms\Domain\Period;

interface IJournalService
{
    /** Validates and books an entry; returns its gapless entry number. */
    public function post(JournalEntry $entry, ?int $userId = null): int;

    public function lockPeriod(int $companyId, Period $period, ?int $userId = null): void;
}
