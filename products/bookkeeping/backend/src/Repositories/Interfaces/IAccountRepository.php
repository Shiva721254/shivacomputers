<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Domain\ChartOfAccounts;

interface IAccountRepository
{
    public function saveChart(int $companyId, ChartOfAccounts $chart): void;

    public function exists(int $companyId, string $code): bool;

    /** @return list<\ScBms\Domain\Account> every account of the company, ordered by code */
    public function listForCompany(int $companyId): array;
}
