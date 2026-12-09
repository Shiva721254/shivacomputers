<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Bank\BankTransaction;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;

final class PdoBankTransactionRepository implements IBankTransactionRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function saveIfNew(int $companyId, BankTransaction $tx): ?int
    {
        $stmt = $this->db->pdo()->prepare(
            'INSERT IGNORE INTO bank_transactions (company_id, external_id, booking_date, amount_cents, counterparty, iban, description)
             VALUES (?, ?, ?, ?, ?, ?, ?)'
        );
        $stmt->execute([
            $companyId, $tx->externalId, $tx->bookingDate->format('Y-m-d'), $tx->amount->cents,
            mb_substr($tx->counterparty, 0, 140), mb_substr($tx->iban, 0, 34), mb_substr($tx->description, 0, 500),
        ]);
        return $stmt->rowCount() === 1 ? (int) $this->db->pdo()->lastInsertId() : null;
    }

    public function find(int $companyId, int $id): ?array
    {
        $stmt = $this->db->pdo()->prepare('SELECT * FROM bank_transactions WHERE company_id = ? AND id = ?');
        $stmt->execute([$companyId, $id]);
        $row = $stmt->fetch();
        return $row === false ? null : $row;
    }

    public function markIgnored(int $id): void
    {
        $this->db->pdo()->prepare("UPDATE bank_transactions SET status = 'ignored' WHERE id = ?")->execute([$id]);
    }

    public function markMatched(int $id, ?int $invoiceId, int $entryNumber): void
    {
        $this->db->pdo()->prepare(
            "UPDATE bank_transactions SET status = 'matched', invoice_id = ?, journal_entry_number = ? WHERE id = ?"
        )->execute([$invoiceId, $entryNumber, $id]);
    }

    public function listForCompany(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT b.id, b.booking_date, b.amount_cents, b.counterparty, b.iban, b.description, b.status, i.invoice_number
             FROM bank_transactions b LEFT JOIN invoices i ON i.id = b.invoice_id
             WHERE b.company_id = ? ORDER BY b.booking_date DESC, b.id DESC'
        );
        $stmt->execute([$companyId]);
        return $stmt->fetchAll();
    }

    public function listBetween(int $companyId, string $from, string $to): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT booking_date, amount_cents, counterparty, iban, description FROM bank_transactions
             WHERE company_id = ? AND booking_date BETWEEN ? AND ? ORDER BY booking_date, id'
        );
        $stmt->execute([$companyId, $from, $to]);
        return $stmt->fetchAll();
    }
}
