<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Models\User;

interface IUserRepository
{
    public function create(string $email, string $passwordHash): int;

    public function findByEmail(string $email): ?User;

    public function findById(int $id): ?User;

    public function saveTotpSecret(int $userId, string $secret): void;
}
