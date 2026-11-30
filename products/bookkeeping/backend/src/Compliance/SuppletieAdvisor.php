<?php

declare(strict_types=1);

namespace ScBms\Compliance;

use DateTimeImmutable;
use ScBms\Domain\Money;
use ScBms\Rules\TaxYearRules;

/**
 * When a filed return turns out wrong: a difference above the threshold (EUR 1,000) needs a
 * suppletie within eight weeks of discovery; a smaller one goes into the next return.
 */
final class SuppletieAdvisor
{
    public function advise(Money $filed, Money $correct, DateTimeImmutable $discoveredOn, TaxYearRules $rules): SuppletieAdvice
    {
        $difference = $correct->subtract($filed);
        if ($difference->isZero()) {
            return new SuppletieAdvice(false, false, $difference, null);
        }
        if ($difference->abs()->cents <= $rules->suppletieThreshold->cents) {
            return new SuppletieAdvice(false, true, $difference, null);
        }
        $deadline = $discoveredOn->modify("+{$rules->suppletieWeeks} weeks");
        return new SuppletieAdvice(true, false, $difference, $deadline);
    }
}
