<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Models\InvoiceRecord;
use ScBms\Posting\DocumentLine;
use ScBms\Repositories\Interfaces\IInvoiceRepository;

final class PdoInvoiceRepository implements IInvoiceRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function save(InvoiceRecord $i): int
    {
        $this->db->pdo()->prepare(
            'INSERT INTO invoices (company_id, contact_id, invoice_number, invoice_date, supply_date, due_date, notes, total_cents, journal_entry_number, is_opening)
             VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)'
        )->execute([
            $i->companyId, $i->contactId, $i->number, $i->invoiceDate->format('Y-m-d'), $i->supplyDate->format('Y-m-d'),
            $i->dueDate->format('Y-m-d'), $i->notes, $i->total->cents, $i->journalEntryNumber, (int) $i->isOpening,
        ]);
        $id = (int) $this->db->pdo()->lastInsertId();
        $this->saveLines($id, $i->lines);
        return $id;
    }

    public function listForCompany(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT i.id, i.invoice_number, i.invoice_date, i.due_date, i.total_cents, i.status, i.sent_at, i.is_opening, c.name AS customer
             FROM invoices i JOIN contacts c ON c.id = i.contact_id WHERE i.company_id = ? ORDER BY i.invoice_date DESC, i.id DESC'
        );
        $stmt->execute([$companyId]);
        return $stmt->fetchAll();
    }

    public function findDetail(int $companyId, int $invoiceId): ?array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT i.id, i.contact_id, i.invoice_number, i.invoice_date, i.supply_date, i.due_date, i.notes, i.total_cents, i.status, i.credits_invoice_id, i.sent_at,
                    c.name AS customer_name, c.email AS customer_email, c.address AS customer_address, c.vat_number AS customer_vat_number, c.country AS customer_country
             FROM invoices i JOIN contacts c ON c.id = i.contact_id WHERE i.company_id = ? AND i.id = ?'
        );
        $stmt->execute([$companyId, $invoiceId]);
        $invoice = $stmt->fetch();
        return $invoice === false ? null : $invoice + ['lines' => $this->findLines($invoiceId)];
    }

    /** @return list<array<string, mixed>> */
    private function findLines(int $invoiceId): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT line_no, description, net_cents, vat_code, vat_cents, account_code FROM invoice_lines WHERE invoice_id = ? ORDER BY line_no'
        );
        $stmt->execute([$invoiceId]);
        return $stmt->fetchAll();
    }

    public function openInvoices(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare("SELECT id, invoice_number, total_cents FROM invoices WHERE company_id = ? AND status = 'issued'");
        $stmt->execute([$companyId]);
        return array_map(static fn (array $r): array => ['id' => (int) $r['id'], 'invoice_number' => $r['invoice_number'], 'total_cents' => (int) $r['total_cents']], $stmt->fetchAll());
    }

    public function markCredited(int $companyId, int $invoiceId, int $creditNoteId): void
    {
        $this->db->pdo()->prepare("UPDATE invoices SET status = 'credited' WHERE company_id = ? AND id = ?")->execute([$companyId, $invoiceId]);
        $this->db->pdo()->prepare("UPDATE invoices SET status = 'paid', credits_invoice_id = ? WHERE company_id = ? AND id = ?")
            ->execute([$invoiceId, $companyId, $creditNoteId]);
    }

    public function markSent(int $companyId, int $invoiceId): void
    {
        $this->db->pdo()->prepare('UPDATE invoices SET sent_at = NOW() WHERE company_id = ? AND id = ?')->execute([$companyId, $invoiceId]);
    }

    public function numberExists(int $companyId, string $number): bool
    {
        $stmt = $this->db->pdo()->prepare('SELECT 1 FROM invoices WHERE company_id = ? AND invoice_number = ?');
        $stmt->execute([$companyId, $number]);
        return $stmt->fetchColumn() !== false;
    }

    public function openingInvoices(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT i.id, i.invoice_number, i.invoice_date, i.due_date, i.total_cents, i.status, c.name AS customer
             FROM invoices i JOIN contacts c ON c.id = i.contact_id WHERE i.company_id = ? AND i.is_opening = 1 ORDER BY i.invoice_number'
        );
        $stmt->execute([$companyId]);
        return $stmt->fetchAll();
    }

    public function markPaid(int $companyId, int $invoiceId): void
    {
        $this->db->pdo()->prepare("UPDATE invoices SET status = 'paid' WHERE company_id = ? AND id = ?")->execute([$companyId, $invoiceId]);
    }

    public function openTotals(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare(
            "SELECT COUNT(*) AS count, COALESCE(SUM(total_cents), 0) AS total_cents FROM invoices WHERE company_id = ? AND status = 'issued'"
        );
        $stmt->execute([$companyId]);
        $row = $stmt->fetch();
        return ['count' => (int) $row['count'], 'total_cents' => (int) $row['total_cents']];
    }

    /** @param list<DocumentLine> $lines */
    private function saveLines(int $invoiceId, array $lines): void
    {
        $stmt = $this->db->pdo()->prepare(
            'INSERT INTO invoice_lines (invoice_id, line_no, description, net_cents, vat_code, vat_cents, account_code) VALUES (?, ?, ?, ?, ?, ?, ?)'
        );
        foreach ($lines as $n => $l) {
            $stmt->execute([$invoiceId, $n + 1, $l->description, $l->net->cents, $l->vatCode->value, $l->vat()->cents, $l->accountCode]);
        }
    }
}
