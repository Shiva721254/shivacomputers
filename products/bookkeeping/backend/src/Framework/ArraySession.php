<?php

declare(strict_types=1);

namespace ScBms\Framework;

/** Session kept in memory: used by tests and the CLI. */
final class ArraySession implements ISession
{
    /** @var array<string, mixed> */
    private array $data = [];

    public function get(string $key): mixed
    {
        return $this->data[$key] ?? null;
    }

    public function set(string $key, mixed $value): void
    {
        $this->data[$key] = $value;
    }

    public function regenerate(): void
    {
        $this->data = [];
    }
}
