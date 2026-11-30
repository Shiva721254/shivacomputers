<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Domain\ChartOfAccounts;

interface IAccountRepository
{
    public function saveChart(int $companyId, ChartOfAccounts $chart): void;

    public function exists(int $companyId, string $code): bool;
}
