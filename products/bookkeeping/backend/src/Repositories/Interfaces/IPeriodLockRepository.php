<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use DateTimeImmutable;
use ScBms\Domain\Period;

interface IPeriodLockRepository
{
    public function lock(int $companyId, Period $period): void;

    public function isLocked(int $companyId, DateTimeImmutable $date): bool;
}
