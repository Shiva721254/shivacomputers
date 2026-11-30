<?php

declare(strict_types=1);

namespace ScBms\Services\Interfaces;

use ScBms\Models\Company;

interface ICompanyService
{
    /** Creates a company with the Dutch default chart of accounts. Returns its id. */
    public function register(Company $company): int;

    /** Registers a company and makes the user its owner. */
    public function registerForUser(Company $company, int $userId): int;
}
