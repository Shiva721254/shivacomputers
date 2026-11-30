<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface INumberSequenceRepository
{
    /** Takes the next gapless number; must run inside a transaction. */
    public function next(int $companyId, string $kind, int $year): int;
}
