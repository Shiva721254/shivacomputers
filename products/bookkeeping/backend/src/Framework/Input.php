<?php

declare(strict_types=1);

namespace ScBms\Framework;

use DateTimeImmutable;
use ScBms\Domain\Money;
use Throwable;

/**
 * Reads typed values from a request body and collects every error at once,
 * so the user sees all problems in one go.
 */
final class Input
{
    /** @var array<string, string> */
    private array $errors = [];

    /** @param array<string, mixed> $data */
    public function __construct(private readonly array $data, private readonly string $prefix = '')
    {
    }

    public function text(string $field, bool $required = true, int $maxLength = 255): string
    {
        $value = trim((string) ($this->data[$field] ?? ''));
        if ($required && $value === '') {
            return $this->fail($field, 'required', '');
        }
        return mb_strlen($value) > $maxLength ? $this->fail($field, 'too_long', '') : $value;
    }

    public function integer(string $field): int
    {
        $value = $this->data[$field] ?? null;
        return is_int($value) || (is_string($value) && ctype_digit($value)) ? (int) $value : $this->fail($field, 'invalid_number', 0);
    }

    public function date(string $field, ?DateTimeImmutable $default = null): DateTimeImmutable
    {
        $value = (string) ($this->data[$field] ?? '');
        if ($value === '' && $default !== null) {
            return $default;
        }
        $date = DateTimeImmutable::createFromFormat('!Y-m-d', $value);
        return $date === false ? $this->fail($field, 'invalid_date', new DateTimeImmutable('today')) : $date;
    }

    public function money(string $field): Money
    {
        try {
            return Money::fromString((string) ($this->data[$field] ?? ''));
        } catch (Throwable) {
            return $this->fail($field, 'invalid_amount', Money::zero());
        }
    }

    /** @return list<array<string, mixed>> */
    public function list(string $field): array
    {
        $value = $this->data[$field] ?? [];
        return is_array($value) && array_is_list($value) ? $value : $this->fail($field, 'invalid_list', []);
    }

    public function child(array $data, string $prefix): self
    {
        return new self($data, $this->prefix . $prefix);
    }

    public function absorb(self $child): void
    {
        $this->errors = array_merge($this->errors, $child->errors);
    }

    public function addError(string $field, string $code): void
    {
        $this->errors[$this->prefix . $field] = $code;
    }

    public function throwIfInvalid(): void
    {
        if ($this->errors !== []) {
            throw new ValidationException($this->errors);
        }
    }

    private function fail(string $field, string $code, mixed $fallback): mixed
    {
        $this->addError($field, $code);
        return $fallback;
    }
}
