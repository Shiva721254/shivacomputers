<?php

declare(strict_types=1);

namespace ScBms\Services;

use ScBms\Domain\ChartOfAccounts;
use ScBms\Framework\Database;
use ScBms\Models\Company;
use ScBms\Repositories\Interfaces\IAccountRepository;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\ICompanyUserRepository;
use ScBms\Services\Interfaces\ICompanyService;

final class CompanyService implements ICompanyService
{
    public function __construct(
        private readonly Database $db,
        private readonly ICompanyRepository $companies,
        private readonly IAccountRepository $accounts,
        private readonly IAuditLogRepository $audit,
        private readonly ICompanyUserRepository $members,
    ) {
    }

    public function registerForUser(Company $company, int $userId): int
    {
        return $this->db->transaction(function () use ($company, $userId): int {
            $id = $this->register($company);
            $this->members->add($id, $userId, 'owner');
            return $id;
        });
    }

    public function register(Company $company): int
    {
        return $this->db->transaction(function () use ($company): int {
            $id = $this->companies->create($company);
            $this->accounts->saveChart($id, ChartOfAccounts::dutchDefault());
            $this->audit->record($id, null, 'company.registered', 'company', (string) $id, ['name' => $company->name]);
            return $id;
        });
    }
}
