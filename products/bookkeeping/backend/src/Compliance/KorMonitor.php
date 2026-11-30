<?php

declare(strict_types=1);

namespace ScBms\Compliance;

use ScBms\Domain\Money;
use ScBms\Rules\TaxYearRules;

/** Watches turnover against the KOR threshold for companies that use, or consider, the scheme. */
final class KorMonitor
{
    public const OK = 'ok';
    public const WARNING = 'warning';   // 80% of the threshold reached
    public const EXCEEDED = 'exceeded';

    public function status(Money $turnoverThisYear, TaxYearRules $rules): string
    {
        $t = $turnoverThisYear->cents;
        $limit = $rules->korThreshold->cents;
        return match (true) {
            $t > $limit => self::EXCEEDED,
            $t * 100 >= $limit * 80 => self::WARNING,
            default => self::OK,
        };
    }
}
