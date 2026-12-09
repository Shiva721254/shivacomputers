<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface IBankCategoryRuleRepository
{
    /** @return array<string, string> payee key => category */
    public function forCompany(int $companyId): array;

    /** Creates the rule, or changes the category of an existing one. */
    public function save(int $companyId, string $payeeKey, string $category): void;
}
