<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use DateTimeImmutable;
use ScBms\Domain\Money;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IPurchaseRepository;

final class PdoPurchaseRepository implements IPurchaseRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function save(int $companyId, string $reference, DateTimeImmutable $date, Money $total, bool $paidFromBank, int $entryNumber): int
    {
        $this->db->pdo()->prepare(
            'INSERT INTO purchases (company_id, reference, purchase_date, total_cents, paid_from_bank, journal_entry_number) VALUES (?, ?, ?, ?, ?, ?)'
        )->execute([$companyId, $reference, $date->format('Y-m-d'), $total->cents, (int) $paidFromBank, $entryNumber]);
        return (int) $this->db->pdo()->lastInsertId();
    }

    public function listForCompany(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT id, reference, purchase_date, total_cents, paid_from_bank, document_id FROM purchases WHERE company_id = ? ORDER BY purchase_date DESC, id DESC'
        );
        $stmt->execute([$companyId]);
        return $stmt->fetchAll();
    }
}
