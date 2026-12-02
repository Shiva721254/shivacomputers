<?php

declare(strict_types=1);

namespace ScBms\Framework;

final class Response
{
    /** @param array<string, string> $headers */
    public function __construct(public readonly int $status, public readonly mixed $body, public readonly array $headers = [])
    {
    }

    public static function json(mixed $data, int $status = 200): self
    {
        return new self($status, $data, ['Content-Type' => 'application/json; charset=utf-8']);
    }

    /** A stored file, shown inline in the browser (PDF or image). */
    public static function file(string $bytes, string $mime, string $filename): self
    {
        $safeName = preg_replace('/[^A-Za-z0-9._-]/', '_', $filename) ?? 'document';
        return new self(200, $bytes, [
            'Content-Type' => $mime, 'Content-Disposition' => "inline; filename=\"{$safeName}\"",
            'X-Content-Type-Options' => 'nosniff', 'Cache-Control' => 'private, no-store',
        ]);
    }

    public function withHeader(string $name, string $value): self
    {
        return new self($this->status, $this->body, [$name => $value] + $this->headers);
    }

    public static function error(HttpException $e): self
    {
        return self::json(['error' => ['code' => $e->errorCode, 'message' => $e->getMessage(), 'details' => $e->details]], $e->status);
    }

    public function send(): void
    {
        http_response_code($this->status);
        foreach ($this->headers as $name => $value) {
            header("{$name}: {$value}");
        }
        $isJson = str_starts_with($this->headers['Content-Type'] ?? 'application/json', 'application/json');
        echo $isJson ? json_encode($this->body, JSON_THROW_ON_ERROR | JSON_UNESCAPED_UNICODE) : (string) $this->body;
    }
}
