<?php

declare(strict_types=1);

namespace ScBms\Rules;

use InvalidArgumentException;
use ScBms\Domain\Money;

/**
 * The Dutch figures of one tax year. A new year = one new data file, no code change.
 */
final readonly class TaxYearRules
{
    /** @param array<string, int> $vatRatesBp */
    public function __construct(
        public int $year,
        public array $vatRatesBp,
        public Money $zelfstandigenaftrek,
        public Money $startersaftrek,
        public int $mkbWinstvrijstellingBp,
        public int $urencriteriumHours,
        public Money $korThreshold,
        public Money $suppletieThreshold,
        public int $suppletieWeeks,
        public int $bewaarplichtYears,
    ) {
    }

    public static function forYear(int $year, ?string $dataDir = null): self
    {
        return self::fromArray(self::loadData($year, $dataDir ?? __DIR__ . '/data'));
    }

    /** @return array<string, mixed> */
    private static function loadData(int $year, string $dataDir): array
    {
        $file = "{$dataDir}/{$year}.php";
        if (!is_file($file)) {
            throw new InvalidArgumentException("No tax rules for {$year}. Add Rules/data/{$year}.php.");
        }
        return require $file;
    }

    /** @param array<string, mixed> $d */
    private static function fromArray(array $d): self
    {
        return new self(
            $d['year'],
            $d['vat_rates_bp'],
            Money::cents($d['zelfstandigenaftrek_cents']),
            Money::cents($d['startersaftrek_cents']),
            $d['mkb_winstvrijstelling_bp'],
            $d['urencriterium_hours'],
            Money::cents($d['kor_threshold_cents']),
            Money::cents($d['suppletie_threshold_cents']),
            $d['suppletie_weeks'],
            $d['bewaarplicht_years'],
        );
    }
}
