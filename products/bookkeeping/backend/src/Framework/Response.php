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
        echo json_encode($this->body, JSON_THROW_ON_ERROR | JSON_UNESCAPED_UNICODE);
    }
}
