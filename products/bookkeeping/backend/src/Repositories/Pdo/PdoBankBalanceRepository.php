<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IBankBalanceRepository;

final class PdoBankBalanceRepository implements IBankBalanceRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function save(int $companyId, string $date, int $amountCents): void
    {
        $this->db->pdo()->prepare(
            'INSERT INTO bank_balances (company_id, balance_date, amount_cents) VALUES (?, ?, ?)
             ON DUPLICATE KEY UPDATE amount_cents = VALUES(amount_cents)'
        )->execute([$companyId, $date, $amountCents]);
    }

    public function latest(int $companyId): ?array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT balance_date, amount_cents FROM bank_balances WHERE company_id = ? ORDER BY balance_date DESC LIMIT 1'
        );
        $stmt->execute([$companyId]);
        $row = $stmt->fetch();
        return $row === false ? null : ['date' => (string) $row['balance_date'], 'amountCents' => (int) $row['amount_cents']];
    }
}
