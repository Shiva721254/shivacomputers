<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

interface ILoginAttemptRepository
{
    public function record(string $email, bool $succeeded): void;

    public function recentFailures(string $email, int $minutes): int;
}
