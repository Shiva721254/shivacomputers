<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface IBankAlertDismissalRepository
{
    /** @return list<string> keys of the alerts the owner dismissed */
    public function keys(int $companyId): array;

    public function dismiss(int $companyId, string $alertKey): void;
}
