<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IBankAlertDismissalRepository;

final class PdoBankAlertDismissalRepository implements IBankAlertDismissalRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function keys(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare('SELECT alert_key FROM bank_alert_dismissals WHERE company_id = ?');
        $stmt->execute([$companyId]);
        return $stmt->fetchAll(\PDO::FETCH_COLUMN);
    }

    public function dismiss(int $companyId, string $alertKey): void
    {
        $this->db->pdo()->prepare('INSERT IGNORE INTO bank_alert_dismissals (company_id, alert_key) VALUES (?, ?)')
            ->execute([$companyId, $alertKey]);
    }
}
