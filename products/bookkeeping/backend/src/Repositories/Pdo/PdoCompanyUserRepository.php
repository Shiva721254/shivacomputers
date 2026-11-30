<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\ICompanyUserRepository;

final class PdoCompanyUserRepository implements ICompanyUserRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function add(int $companyId, int $userId, string $role): void
    {
        $this->db->pdo()->prepare('INSERT INTO company_users (company_id, user_id, role) VALUES (?, ?, ?)')->execute([$companyId, $userId, $role]);
    }

    public function hasAccess(int $companyId, int $userId): bool
    {
        $stmt = $this->db->pdo()->prepare('SELECT 1 FROM company_users WHERE company_id = ? AND user_id = ?');
        $stmt->execute([$companyId, $userId]);
        return $stmt->fetchColumn() !== false;
    }

    public function companiesForUser(int $userId): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT c.id, c.name, cu.role FROM company_users cu JOIN companies c ON c.id = cu.company_id WHERE cu.user_id = ? ORDER BY c.name'
        );
        $stmt->execute([$userId]);
        return array_map(fn (array $r) => ['id' => (int) $r['id'], 'name' => $r['name'], 'role' => $r['role']], $stmt->fetchAll());
    }
}
