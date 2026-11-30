<?php

declare(strict_types=1);

namespace ScBms\Domain;

use InvalidArgumentException;
use ScBms\Vat\VatCode;

final readonly class JournalLine
{
    public function __construct(
        public string $accountCode,
        public Money $debit,
        public Money $credit,
        public ?VatCode $vatCode = null,
        public ?Money $vatBase = null,
    ) {
        if ($debit->isNegative() || $credit->isNegative()) {
            throw new InvalidArgumentException('Debit and credit must not be negative.');
        }
        if (!$debit->isZero() && !$credit->isZero()) {
            throw new InvalidArgumentException('A line is either debit or credit.');
        }
    }

    public static function debit(string $account, Money $amount, ?VatCode $code = null, ?Money $base = null): self
    {
        return new self($account, $amount, Money::zero(), $code, $base);
    }

    public static function credit(string $account, Money $amount, ?VatCode $code = null, ?Money $base = null): self
    {
        return new self($account, Money::zero(), $amount, $code, $base);
    }
}
