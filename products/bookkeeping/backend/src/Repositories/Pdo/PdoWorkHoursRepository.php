<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use DateTimeImmutable;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IWorkHoursRepository;

final class PdoWorkHoursRepository implements IWorkHoursRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function add(int $companyId, DateTimeImmutable $date, int $minutes, string $description): int
    {
        $this->db->pdo()->prepare('INSERT INTO work_hours (company_id, work_date, minutes, description) VALUES (?, ?, ?, ?)')
            ->execute([$companyId, $date->format('Y-m-d'), $minutes, $description]);
        return (int) $this->db->pdo()->lastInsertId();
    }

    public function delete(int $companyId, int $id): bool
    {
        $stmt = $this->db->pdo()->prepare('DELETE FROM work_hours WHERE company_id = ? AND id = ?');
        $stmt->execute([$companyId, $id]);
        return $stmt->rowCount() === 1;
    }

    public function listForYear(int $companyId, int $year): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT id, work_date, minutes, description FROM work_hours WHERE company_id = ? AND YEAR(work_date) = ? ORDER BY work_date DESC, id DESC'
        );
        $stmt->execute([$companyId, $year]);
        return $stmt->fetchAll();
    }

    public function totalMinutes(int $companyId, int $year): int
    {
        $stmt = $this->db->pdo()->prepare('SELECT COALESCE(SUM(minutes), 0) FROM work_hours WHERE company_id = ? AND YEAR(work_date) = ?');
        $stmt->execute([$companyId, $year]);
        return (int) $stmt->fetchColumn();
    }
}
