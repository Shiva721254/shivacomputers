<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface ICompanyUserRepository
{
    public function add(int $companyId, int $userId, string $role): void;

    public function hasAccess(int $companyId, int $userId): bool;

    /** @return list<array{id: int, name: string, role: string}> */
    public function companiesForUser(int $userId): array;
}
