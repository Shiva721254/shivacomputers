<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Domain\Account;
use ScBms\Domain\AccountType;
use ScBms\Domain\ChartOfAccounts;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IAccountRepository;

final class PdoAccountRepository implements IAccountRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function saveChart(int $companyId, ChartOfAccounts $chart): void
    {
        $stmt = $this->db->pdo()->prepare(
            'INSERT INTO accounts (company_id, code, name_nl, name_en, type) VALUES (?, ?, ?, ?, ?)'
        );
        foreach ($chart->all() as $account) {
            $stmt->execute([$companyId, $account->code, $account->nameNl, $account->nameEn, $account->type->value]);
        }
    }

    public function exists(int $companyId, string $code): bool
    {
        $stmt = $this->db->pdo()->prepare('SELECT 1 FROM accounts WHERE company_id = ? AND code = ?');
        $stmt->execute([$companyId, $code]);
        return $stmt->fetchColumn() !== false;
    }

    public function listForCompany(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare('SELECT code, name_nl, name_en, type FROM accounts WHERE company_id = ? ORDER BY code');
        $stmt->execute([$companyId]);
        return array_map(
            static fn (array $r) => new Account($r['code'], $r['name_nl'], $r['name_en'], AccountType::from($r['type'])),
            $stmt->fetchAll(\PDO::FETCH_ASSOC),
        );
    }
}
