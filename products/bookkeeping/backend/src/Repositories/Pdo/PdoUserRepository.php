<?php

declare(strict_types=1);

namespace ScBms\Repositories\Pdo;

use ScBms\Framework\Database;
use ScBms\Models\User;
use ScBms\Repositories\Interfaces\IUserRepository;

final class PdoUserRepository implements IUserRepository
{
    public function __construct(private readonly Database $db)
    {
    }

    public function create(string $email, string $passwordHash): int
    {
        $this->db->pdo()->prepare('INSERT INTO users (email, password_hash) VALUES (?, ?)')->execute([strtolower($email), $passwordHash]);
        return (int) $this->db->pdo()->lastInsertId();
    }

    public function findByEmail(string $email): ?User
    {
        return $this->findOne('SELECT * FROM users WHERE email = ?', strtolower(trim($email)));
    }

    public function findById(int $id): ?User
    {
        return $this->findOne('SELECT * FROM users WHERE id = ?', $id);
    }

    public function saveTotpSecret(int $userId, string $secret): void
    {
        $this->db->pdo()->prepare('UPDATE users SET totp_secret = ? WHERE id = ?')->execute([$secret, $userId]);
    }

    private function findOne(string $sql, int|string $value): ?User
    {
        $stmt = $this->db->pdo()->prepare($sql);
        $stmt->execute([$value]);
        $row = $stmt->fetch();
        return $row === false ? null : new User((int) $row['id'], $row['email'], $row['password_hash'], $row['totp_secret']);
    }
}
