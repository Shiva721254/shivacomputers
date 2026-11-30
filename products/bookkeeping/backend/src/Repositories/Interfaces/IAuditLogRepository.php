<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface IAuditLogRepository
{
    /** @param array<string, mixed> $details */
    public function record(int $companyId, ?int $userId, string $action, string $subjectType, string $subjectId, array $details = []): void;
}
