<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use DateTimeImmutable;
use ScBms\Domain\Period;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IPeriodLockRepository;

final class PdoPeriodLockRepository implements IPeriodLockRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function lock(int $companyId, Period $period): void
    {
        $this->db->pdo()
            ->prepare('INSERT IGNORE INTO period_locks (company_id, year, first_month, last_month) VALUES (?, ?, ?, ?)')
            ->execute([$companyId, $period->year, $period->firstMonth, $period->lastMonth]);
    }

    public function isLocked(int $companyId, DateTimeImmutable $date): bool
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT 1 FROM period_locks WHERE company_id = ? AND year = ? AND ? BETWEEN first_month AND last_month'
        );
        $stmt->execute([$companyId, (int) $date->format('Y'), (int) $date->format('n')]);
        return $stmt->fetchColumn() !== false;
    }
}
