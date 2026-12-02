<?php

declare(strict_types=1);

namespace ScBms\Services;

use InvalidArgumentException;
use ScBms\Documents\DocumentStorage;
use ScBms\Framework\HttpException;
use ScBms\Framework\ValidationException;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\IDocumentRepository;

/** Receipts (photo or PDF) attached to purchases, kept for the 7-year bewaarplicht. */
final class DocumentService
{
    public function __construct(
        private readonly IDocumentRepository $documents,
        private readonly DocumentStorage $storage,
        private readonly IAuditLogRepository $audit,
    ) {
    }

    /** @return int the document id */
    public function attachReceipt(int $companyId, int $userId, int $purchaseId, string $name, string $base64): int
    {
        $bytes = base64_decode($base64, true);
        if ($bytes === false || $bytes === '' || strlen($bytes) > DocumentStorage::MAX_BYTES) {
            throw new ValidationException(['file' => 'invalid_or_too_large']);
        }
        try {
            $stored = $this->storage->store($companyId, $bytes);
        } catch (InvalidArgumentException) {
            throw new ValidationException(['file' => 'unsupported_type']);
        }
        $id = $this->documents->create($companyId, 'receipt', $name, $stored['path'], $stored['sha256'], strlen($bytes));
        if (!$this->documents->attachToPurchase($companyId, $purchaseId, $id)) {
            throw new HttpException(404, 'not_found', 'Purchase not found.');
        }
        $this->audit->record($companyId, $userId, 'document.attached', 'purchase', (string) $purchaseId, ['document' => $id]);
        return $id;
    }

    /** @return array{bytes: string, mime: string, name: string} */
    public function download(int $companyId, int $documentId): array
    {
        $doc = $this->documents->find($companyId, $documentId) ?? throw new HttpException(404, 'not_found', 'Document not found.');
        $ext = pathinfo((string) $doc['storage_path'], PATHINFO_EXTENSION);
        $mime = (string) array_search($ext, DocumentStorage::TYPES, true);
        return ['bytes' => $this->storage->read((string) $doc['storage_path']), 'mime' => $mime, 'name' => (string) $doc['original_name']];
    }
}
