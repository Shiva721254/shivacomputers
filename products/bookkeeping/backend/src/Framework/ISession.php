<?php

declare(strict_types=1);

namespace ScBms\Framework;

interface ISession
{
    public function get(string $key): mixed;

    public function set(string $key, mixed $value): void;

    /** Drops all data and issues a new session id (after login and logout). */
    public function regenerate(): void;
}
