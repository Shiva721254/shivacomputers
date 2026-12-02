<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\ITrustedDeviceRepository;

final class PdoTrustedDeviceRepository implements ITrustedDeviceRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function add(int $userId, string $tokenHash, \DateTimeImmutable $expiresAt): void
    {
        $this->db->pdo()->prepare('INSERT INTO trusted_devices (user_id, token_hash, expires_at) VALUES (?, ?, ?)')
            ->execute([$userId, $tokenHash, $expiresAt->format('Y-m-d H:i:s')]);
    }

    public function isTrusted(int $userId, string $tokenHash, \DateTimeImmutable $now): bool
    {
        $stmt = $this->db->pdo()->prepare('SELECT 1 FROM trusted_devices WHERE user_id = ? AND token_hash = ? AND expires_at > ?');
        $stmt->execute([$userId, $tokenHash, $now->format('Y-m-d H:i:s')]);
        return $stmt->fetchColumn() !== false;
    }
}
