<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface ITrustedDeviceRepository
{
    public function add(int $userId, string $tokenHash, \DateTimeImmutable $expiresAt): void;

    public function isTrusted(int $userId, string $tokenHash, \DateTimeImmutable $now): bool;
}
