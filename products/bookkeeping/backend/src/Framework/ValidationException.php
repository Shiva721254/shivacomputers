<?php

declare(strict_types=1);

namespace ScBms\Framework;

use RuntimeException;

/** Input that breaks a business rule; the API answers 422 with the field errors. */
final class ValidationException extends RuntimeException
{
    /** @param array<string, string> $errors field => error code */
    public function __construct(public readonly array $errors)
    {
        parent::__construct('The input is not valid.');
    }
}
