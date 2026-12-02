<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use DateTimeImmutable;
use ScBms\Domain\FilingFrequency;
use ScBms\Framework\Database;
use ScBms\Models\Company;
use ScBms\Repositories\Interfaces\ICompanyRepository;

final class PdoCompanyRepository implements ICompanyRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function create(Company $company): int
    {
        $sql = 'INSERT INTO companies (name, address, kvk_number, vat_number, filing_frequency, bookkeeping_start)
                VALUES (:name, :address, :kvk, :vat, :freq, :start)';
        $this->db->pdo()->prepare($sql)->execute([
            'name' => $company->name, 'address' => $company->address, 'kvk' => $company->kvkNumber,
            'vat' => $company->vatNumber, 'freq' => $company->filingFrequency->value,
            'start' => $company->bookkeepingStart->format('Y-m-d'),
        ]);
        return (int) $this->db->pdo()->lastInsertId();
    }

    public function updateSettings(int $id, string $iban, string $email): void
    {
        $this->db->pdo()->prepare('UPDATE companies SET iban = ?, email = ? WHERE id = ?')->execute([$iban, $email, $id]);
    }

    public function findById(int $id): ?Company
    {
        $stmt = $this->db->pdo()->prepare('SELECT * FROM companies WHERE id = ?');
        $stmt->execute([$id]);
        $row = $stmt->fetch();
        return $row === false ? null : $this->toCompany($row);
    }

    /** @param array<string, mixed> $row */
    private function toCompany(array $row): Company
    {
        return new Company(
            (int) $row['id'], $row['name'], $row['address'], $row['kvk_number'], $row['vat_number'],
            FilingFrequency::from($row['filing_frequency']), new DateTimeImmutable($row['bookkeeping_start']),
            (string) ($row['iban'] ?? ''), (string) ($row['email'] ?? ''),
        );
    }
}
