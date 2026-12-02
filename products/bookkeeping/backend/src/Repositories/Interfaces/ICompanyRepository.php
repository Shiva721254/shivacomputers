<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Models\Company;

interface ICompanyRepository
{
    public function create(Company $company): int;

    public function updateSettings(int $id, string $iban, string $email): void;

    public function findById(int $id): ?Company;
}
