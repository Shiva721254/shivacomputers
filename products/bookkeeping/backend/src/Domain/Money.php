<?php

declare(strict_types=1);

namespace ScBms\Domain;

use InvalidArgumentException;

/**
 * An exact euro amount stored as integer cents. Never a float.
 */
final readonly class Money
{
    private function __construct(public int $cents)
    {
    }

    public static function cents(int $cents): self
    {
        return new self($cents);
    }

    public static function zero(): self
    {
        return new self(0);
    }

    /** Parses "1234.56", "1234,56", "-0.5" or "12". */
    public static function fromString(string $amount): self
    {
        $normalised = str_replace(',', '.', trim($amount));
        if (preg_match('/^(-)?(\d+)(?:\.(\d{1,2}))?$/', $normalised, $m) !== 1) {
            throw new InvalidArgumentException("Invalid amount: {$amount}");
        }
        $cents = (int) $m[2] * 100 + (int) str_pad($m[3] ?? '0', 2, '0');
        return new self($m[1] === '-' ? -$cents : $cents);
    }

    public function add(self $other): self
    {
        return new self($this->cents + $other->cents);
    }

    public function subtract(self $other): self
    {
        return new self($this->cents - $other->cents);
    }

    public function negate(): self
    {
        return new self(-$this->cents);
    }

    /**
     * Multiplies by a percentage given in basis points (21% = 2100), rounding half away from zero.
     */
    public function percentage(int $basisPoints): self
    {
        $raw = $this->cents * $basisPoints;
        $sign = $raw < 0 ? -1 : 1;
        $rounded = intdiv(abs($raw) + 5000, 10000);
        return new self($sign * $rounded);
    }

    public function isZero(): bool
    {
        return $this->cents === 0;
    }

    public function isNegative(): bool
    {
        return $this->cents < 0;
    }

    public function abs(): self
    {
        return new self(abs($this->cents));
    }

    public function equals(self $other): bool
    {
        return $this->cents === $other->cents;
    }

    /** Whole euros rounded down, as the Belastingdienst asks for in the btw-aangifte. */
    public function wholeEurosDown(): int
    {
        return intdiv($this->cents, 100);
    }

    public function format(): string
    {
        $sign = $this->cents < 0 ? '-' : '';
        $abs = abs($this->cents);
        return sprintf('%s%d.%02d', $sign, intdiv($abs, 100), $abs % 100);
    }
}
