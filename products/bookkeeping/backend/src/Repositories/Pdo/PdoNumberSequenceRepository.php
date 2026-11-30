<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\INumberSequenceRepository;

/** Gapless numbering: the row is locked (FOR UPDATE) until the surrounding transaction ends. */
final class PdoNumberSequenceRepository implements INumberSequenceRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function next(int $companyId, string $kind, int $year): int
    {
        $pdo = $this->db->pdo();
        $pdo->prepare('INSERT IGNORE INTO number_sequences (company_id, kind, year) VALUES (?, ?, ?)')
            ->execute([$companyId, $kind, $year]);
        $select = $pdo->prepare('SELECT next_value FROM number_sequences WHERE company_id = ? AND kind = ? AND year = ? FOR UPDATE');
        $select->execute([$companyId, $kind, $year]);
        $value = (int) $select->fetchColumn();
        $pdo->prepare('UPDATE number_sequences SET next_value = next_value + 1 WHERE company_id = ? AND kind = ? AND year = ?')
            ->execute([$companyId, $kind, $year]);
        return $value;
    }
}
