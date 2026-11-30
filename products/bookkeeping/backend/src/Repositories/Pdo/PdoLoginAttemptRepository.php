<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\ILoginAttemptRepository;

/** Stores only a hash of the e-mail address, never the address itself. */
final class PdoLoginAttemptRepository implements ILoginAttemptRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function record(string $email, bool $succeeded): void
    {
        $this->db->pdo()->prepare('INSERT INTO login_attempts (email_hash, succeeded) VALUES (?, ?)')
            ->execute([$this->hash($email), (int) $succeeded]);
    }

    public function recentFailures(string $email, int $minutes): int
    {
        $stmt = $this->db->pdo()->prepare(
            'SELECT COUNT(*) FROM login_attempts WHERE email_hash = ? AND succeeded = 0 AND attempted_at > (NOW() - INTERVAL ? MINUTE)'
        );
        $stmt->execute([$this->hash($email), $minutes]);
        return (int) $stmt->fetchColumn();
    }

    private function hash(string $email): string
    {
        return hash('sha256', strtolower(trim($email)));
    }
}
