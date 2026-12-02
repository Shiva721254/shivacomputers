<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IDocumentRepository;

final class PdoDocumentRepository implements IDocumentRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function create(int $companyId, string $kind, string $originalName, string $path, string $sha256, int $size): int
    {
        $this->db->pdo()->prepare(
            'INSERT INTO documents (company_id, kind, original_name, storage_path, sha256, size_bytes) VALUES (?, ?, ?, ?, ?, ?)'
        )->execute([$companyId, $kind, mb_substr($originalName, 0, 255), $path, $sha256, $size]);
        return (int) $this->db->pdo()->lastInsertId();
    }

    public function find(int $companyId, int $id): ?array
    {
        $stmt = $this->db->pdo()->prepare('SELECT * FROM documents WHERE company_id = ? AND id = ?');
        $stmt->execute([$companyId, $id]);
        $row = $stmt->fetch();
        return $row === false ? null : $row;
    }

    public function attachToPurchase(int $companyId, int $purchaseId, int $documentId): bool
    {
        $stmt = $this->db->pdo()->prepare('UPDATE purchases SET document_id = ? WHERE company_id = ? AND id = ?');
        $stmt->execute([$documentId, $companyId, $purchaseId]);
        return $stmt->rowCount() === 1;
    }
}
