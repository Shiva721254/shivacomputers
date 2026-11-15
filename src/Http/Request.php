<?php

declare(strict_types=1);

namespace ShivaAssist\Http;

/** Immutable view of the incoming HTTP request: only what the application needs. */
final class Request
{
    public readonly string $method;
    public readonly string $path;

    /** @param array<string, string> $query */
    public function __construct(
        string $method,
        string $uri,
        public readonly array $query = [],
        public readonly bool $https = false,
    ) {
        $this->method = strtoupper($method);
        $path = (string) (parse_url($uri, PHP_URL_PATH) ?? '/');
        $this->path = $path === '' ? '/' : $path;
    }

    public static function fromGlobals(): self
    {
        $https = (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off')
            || (($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https');

        $query = [];
        foreach ($_GET as $key => $value) {
            if (is_string($key) && is_string($value)) {
                $query[$key] = $value;
            }
        }

        return new self($_SERVER['REQUEST_METHOD'] ?? 'GET', $_SERVER['REQUEST_URI'] ?? '/', $query, $https);
    }

    /** Build a request from a URI that may contain a query string (used by tests). */
    public static function create(string $method, string $uri, bool $https = false): self
    {
        parse_str((string) (parse_url($uri, PHP_URL_QUERY) ?? ''), $query);
        $clean = array_filter($query, static fn ($v, $k): bool => is_string($k) && is_string($v), ARRAY_FILTER_USE_BOTH);

        return new self($method, $uri, $clean, $https);
    }

    public function isReadOnly(): bool
    {
        return $this->method === 'GET' || $this->method === 'HEAD';
    }

    public function isApi(): bool
    {
        return str_starts_with($this->path, '/api/');
    }

    public function query(string $key, ?string $default = null): ?string
    {
        return $this->query[$key] ?? $default;
    }
}
