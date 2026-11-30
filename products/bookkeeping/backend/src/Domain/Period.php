<?php

declare(strict_types=1);

namespace ScBms\Domain;

use DateTimeImmutable;
use InvalidArgumentException;

/**
 * A run of whole months inside one calendar year, e.g. Q1 2027 = months 1 to 3.
 */
final readonly class Period
{
    private function __construct(public int $year, public int $firstMonth, public int $lastMonth)
    {
    }

    public static function of(int $year, int $firstMonth, int $lastMonth): self
    {
        if ($firstMonth < 1 || $lastMonth > 12 || $firstMonth > $lastMonth) {
            throw new InvalidArgumentException('Invalid period months.');
        }
        return new self($year, $firstMonth, $lastMonth);
    }

    public function start(): DateTimeImmutable
    {
        return new DateTimeImmutable(sprintf('%d-%02d-01', $this->year, $this->firstMonth));
    }

    public function end(): DateTimeImmutable
    {
        return (new DateTimeImmutable(sprintf('%d-%02d-01', $this->year, $this->lastMonth)))->modify('last day of this month');
    }

    public function contains(DateTimeImmutable $date): bool
    {
        $d = $date->format('Y-m-d');
        return $d >= $this->start()->format('Y-m-d') && $d <= $this->end()->format('Y-m-d');
    }

    public function label(): string
    {
        if ($this->firstMonth === 1 && $this->lastMonth === 12) {
            return (string) $this->year;
        }
        if ($this->lastMonth - $this->firstMonth === 2 && ($this->firstMonth - 1) % 3 === 0) {
            return sprintf('Q%d %d', intdiv($this->firstMonth - 1, 3) + 1, $this->year);
        }
        return sprintf('%d-%02d', $this->year, $this->firstMonth);
    }
}
