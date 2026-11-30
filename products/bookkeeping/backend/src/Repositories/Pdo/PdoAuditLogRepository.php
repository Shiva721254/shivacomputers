<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IAuditLogRepository;

/** Append-only: the application never updates or deletes audit rows. */
final class PdoAuditLogRepository implements IAuditLogRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function record(int $companyId, ?int $userId, string $action, string $subjectType, string $subjectId, array $details = []): void
    {
        $this->db->pdo()
            ->prepare('INSERT INTO audit_log (company_id, user_id, action, subject_type, subject_id, details) VALUES (?, ?, ?, ?, ?, ?)')
            ->execute([$companyId, $userId, $action, $subjectType, $subjectId, json_encode($details, JSON_THROW_ON_ERROR)]);
    }
}
