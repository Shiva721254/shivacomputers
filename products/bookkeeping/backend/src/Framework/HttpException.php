<?php

declare(strict_types=1);

namespace ScBms\Framework;

use RuntimeException;

/** An error with an HTTP status and a stable code the frontend can translate. */
final class HttpException extends RuntimeException
{
    /** @param array<string, mixed> $details */
    public function __construct(public readonly int $status, public readonly string $errorCode, string $message, public readonly array $details = [])
    {
        parent::__construct($message);
    }
}
