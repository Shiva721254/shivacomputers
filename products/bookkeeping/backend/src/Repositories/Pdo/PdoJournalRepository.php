<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use DateTimeImmutable;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Domain\Period;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IJournalRepository;
use ScBms\Vat\VatCode;

final class PdoJournalRepository implements IJournalRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function save(JournalEntry $entry, int $entryNumber): int
    {
        $this->db->pdo()->prepare(
            'INSERT INTO journal_entries (company_id, entry_number, entry_date, description, reference) VALUES (?, ?, ?, ?, ?)'
        )->execute([$entry->companyId, $entryNumber, $entry->date->format('Y-m-d'), $entry->description, $entry->reference]);
        $entryId = (int) $this->db->pdo()->lastInsertId();
        $this->saveLines($entryId, $entry->lines);
        return $entryId;
    }

    public function findInPeriod(int $companyId, Period $period): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT * FROM journal_entries WHERE company_id = ? AND entry_date BETWEEN ? AND ? ORDER BY entry_number'
        );
        $stmt->execute([$companyId, $period->start()->format('Y-m-d'), $period->end()->format('Y-m-d')]);
        return array_map(fn (array $row) => $this->toEntry($row), $stmt->fetchAll());
    }

    public function balanceByType(int $companyId, \ScBms\Domain\AccountType $type, ?Period $period = null): Money
    {
        $sql = 'SELECT COALESCE(SUM(l.debit_cents - l.credit_cents), 0) FROM journal_lines l
                JOIN journal_entries e ON e.id = l.entry_id
                JOIN accounts a ON a.company_id = e.company_id AND a.code = l.account_code
                WHERE e.company_id = ? AND a.type = ?';
        $params = [$companyId, $type->value];
        if ($period !== null) {
            $sql .= ' AND e.entry_date BETWEEN ? AND ?';
            array_push($params, $period->start()->format('Y-m-d'), $period->end()->format('Y-m-d'));
        }
        $stmt = $this->db->pdo()->prepare($sql);
        $stmt->execute($params);
        return Money::cents((int) $stmt->fetchColumn());
    }

    public function accountBalances(int $companyId, ?\DateTimeImmutable $from, \DateTimeImmutable $to): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT a.code, a.name_nl, a.name_en, a.type, SUM(l.debit_cents - l.credit_cents) AS cents
             FROM journal_lines l JOIN journal_entries e ON e.id = l.entry_id
             JOIN accounts a ON a.company_id = e.company_id AND a.code = l.account_code
             WHERE e.company_id = ? AND e.entry_date BETWEEN ? AND ?
             GROUP BY a.code, a.name_nl, a.name_en, a.type HAVING cents <> 0 ORDER BY a.code'
        );
        $stmt->execute([$companyId, $from?->format('Y-m-d') ?? '1900-01-01', $to->format('Y-m-d')]);
        return array_map(static fn (array $r): array => ['cents' => (int) $r['cents']] + $r, $stmt->fetchAll());
    }

    public function journalLines(int $companyId, int $year): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT e.entry_number, e.entry_date, e.description, e.reference, l.account_code, l.debit_cents, l.credit_cents, l.vat_code
             FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.id
             WHERE e.company_id = ? AND YEAR(e.entry_date) = ? ORDER BY e.entry_number, l.line_no'
        );
        $stmt->execute([$companyId, $year]);
        return $stmt->fetchAll();
    }

    public function balance(int $companyId, string $accountCode): Money
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT COALESCE(SUM(l.debit_cents - l.credit_cents), 0) FROM journal_lines l
             JOIN journal_entries e ON e.id = l.entry_id WHERE e.company_id = ? AND l.account_code = ?'
        );
        $stmt->execute([$companyId, $accountCode]);
        return Money::cents((int) $stmt->fetchColumn());
    }

    public function balancesByReference(int $companyId, string $reference): array
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT l.account_code, SUM(l.debit_cents - l.credit_cents) AS cents FROM journal_lines l
             JOIN journal_entries e ON e.id = l.entry_id
             WHERE e.company_id = ? AND e.reference = ? GROUP BY l.account_code'
        );
        $stmt->execute([$companyId, $reference]);
        $balances = [];
        foreach ($stmt->fetchAll(\PDO::FETCH_ASSOC) as $row) {
            $balances[(string) $row['account_code']] = Money::cents((int) $row['cents']);
        }
        return $balances;
    }

    /** @param list<JournalLine> $lines */
    private function saveLines(int $entryId, array $lines): void
    {
        $stmt = $this->db->pdo()->prepare(
            'INSERT INTO journal_lines (entry_id, line_no, account_code, debit_cents, credit_cents, vat_code, vat_base_cents)
             VALUES (?, ?, ?, ?, ?, ?, ?)'
        );
        foreach ($lines as $index => $line) {
            $stmt->execute([
                $entryId, $index + 1, $line->accountCode, $line->debit->cents, $line->credit->cents,
                $line->vatCode?->value, $line->vatBase?->cents,
            ]);
        }
    }

    /** @param array<string, mixed> $row */
    private function toEntry(array $row): JournalEntry
    {
        $stmt = $this->db->pdo()->prepare('SELECT * FROM journal_lines WHERE entry_id = ? ORDER BY line_no');
        $stmt->execute([$row['id']]);
        $lines = array_map(fn (array $l) => $this->toLine($l), $stmt->fetchAll());
        return new JournalEntry(
            (int) $row['company_id'], new DateTimeImmutable($row['entry_date']), $row['description'], $lines, $row['reference'],
        );
    }

    /** @param array<string, mixed> $l */
    private function toLine(array $l): JournalLine
    {
        return new JournalLine(
            $l['account_code'],
            Money::cents((int) $l['debit_cents']),
            Money::cents((int) $l['credit_cents']),
            $l['vat_code'] === null ? null : VatCode::from($l['vat_code']),
            $l['vat_base_cents'] === null ? null : Money::cents((int) $l['vat_base_cents']),
        );
    }
}
