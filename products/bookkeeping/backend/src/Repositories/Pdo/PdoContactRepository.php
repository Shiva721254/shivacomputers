<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Models\Contact;
use ScBms\Repositories\Interfaces\IContactRepository;

final class PdoContactRepository implements IContactRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function create(Contact $c): int
    {
        $this->db->pdo()->prepare(
            'INSERT INTO contacts (company_id, kind, name, address, email, vat_number, country) VALUES (?, ?, ?, ?, ?, ?, ?)'
        )->execute([$c->companyId, $c->kind, $c->name, $c->address, $c->email, $c->vatNumber, $c->country]);
        return (int) $this->db->pdo()->lastInsertId();
    }

    public function find(int $companyId, int $contactId): ?Contact
    {
        $stmt = $this->db->pdo()->prepare('SELECT * FROM contacts WHERE company_id = ? AND id = ?');
        $stmt->execute([$companyId, $contactId]);
        $row = $stmt->fetch();
        return $row === false ? null : $this->toContact($row);
    }

    public function listForCompany(int $companyId): array
    {
        $stmt = $this->db->pdo()->prepare('SELECT * FROM contacts WHERE company_id = ? ORDER BY name');
        $stmt->execute([$companyId]);
        return array_map(fn (array $row) => $this->toContact($row), $stmt->fetchAll());
    }

    /** @param array<string, mixed> $r */
    private function toContact(array $r): Contact
    {
        return new Contact((int) $r['id'], (int) $r['company_id'], $r['kind'], $r['name'], $r['address'], $r['email'], $r['vat_number'], $r['country']);
    }
}
