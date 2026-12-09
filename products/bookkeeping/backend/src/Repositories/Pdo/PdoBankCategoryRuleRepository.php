<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IBankCategoryRuleRepository;

final class PdoBankCategoryRuleRepository implements IBankCategoryRuleRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function forCompany(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare('SELECT payee_key, category FROM bank_category_rules WHERE company_id = ?');
        $stmt->execute([$companyId]);
        return $stmt->fetchAll(\PDO::FETCH_KEY_PAIR);
    }

    public function save(int $companyId, string $payeeKey, string $category): void
    {
        $this->db->pdo()->prepare(
            'INSERT INTO bank_category_rules (company_id, payee_key, category) VALUES (?, ?, ?)
             ON DUPLICATE KEY UPDATE category = VALUES(category)'
        )->execute([$companyId, $payeeKey, $category]);
    }
}
