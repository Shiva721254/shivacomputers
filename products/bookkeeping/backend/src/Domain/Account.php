<?php

declare(strict_types=1);

namespace ScBms\Domain;

final readonly class Account
{
    public function __construct(
        public string $code,
        public string $nameNl,
        public string $nameEn,
        public AccountType $type,
    ) {
    }
}
