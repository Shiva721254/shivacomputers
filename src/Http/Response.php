<?php

declare(strict_types=1);

namespace ShivaAssist\Http;

final class Response
{
    /** @param array<string, string> $headers */
    public function __construct(
        public readonly int $status = 200,
        public readonly string $body = '',
        public readonly array $headers = [],
    ) {
    }

    public static function html(string $body, int $status = 200): self
    {
        return new self($status, $body, ['Content-Type' => 'text/html; charset=UTF-8']);
    }

    /** @param array<string, mixed> $data */
    public static function json(array $data, int $status = 200, string $type = 'application/json'): self
    {
        $body = json_encode($data, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR);

        return new self($status, $body . "\n", ['Content-Type' => $type . '; charset=UTF-8']);
    }

    /** RFC 9457 problem details, the standard error body for the API. */
    public static function problem(int $status, string $title, string $detail): self
    {
        return self::json(['type' => 'about:blank', 'title' => $title, 'status' => $status, 'detail' => $detail], $status, 'application/problem+json');
    }

    public static function xml(string $body): self
    {
        return new self(200, $body, ['Content-Type' => 'application/xml; charset=UTF-8']);
    }

    public static function redirect(string $location, int $status = 302): self
    {
        return new self($status, '', ['Location' => $location]);
    }

    public function withHeader(string $name, string $value): self
    {
        $headers = $this->headers;
        $headers[$name] = $value;

        return new self($this->status, $this->body, $headers);
    }

    public function header(string $name): ?string
    {
        return $this->headers[$name] ?? null;
    }

    public function send(bool $includeBody = true): void
    {
        http_response_code($this->status);
        foreach ($this->headers as $name => $value) {
            header($name . ': ' . $value);
        }
        if ($includeBody) {
            echo $this->body;
        }
    }
}
