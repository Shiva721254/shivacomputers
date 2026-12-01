<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface IDocumentRepository
{
    public function create(int $companyId, string $kind, string $originalName, string $path, string $sha256, int $size): int;

    /** @return array<string, mixed>|null */
    public function find(int $companyId, int $id): ?array;

    public function attachToPurchase(int $companyId, int $purchaseId, int $documentId): bool;
}
