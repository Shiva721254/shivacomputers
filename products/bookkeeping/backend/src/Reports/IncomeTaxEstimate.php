<?php

declare(strict_types=1);

namespace ScBms\Reports;

use ScBms\Domain\Money;
use ScBms\Rules\TaxYearRules;

/**
 * Winst uit onderneming → belastbare winst, for the income tax return (IB).
 * Order of the law: ondernemersaftrek (zelfstandigen- and startersaftrek, only with the
 * urencriterium met and never more than the profit), then the MKB-winstvrijstelling.
 */
final class IncomeTaxEstimate
{
    /** @return array<string, int|bool> amounts in cents */
    public function calculate(Money $profit, TaxYearRules $rules, int $hours, bool $starter): array
    {
        $hoursMet = $hours >= $rules->urencriteriumHours;
        $deduction = $hoursMet ? $rules->zelfstandigenaftrek->cents + ($starter ? $rules->startersaftrek->cents : 0) : 0;
        $deduction = max(0, min($deduction, $profit->cents));
        $afterDeduction = $profit->cents - $deduction;
        $mkb = $afterDeduction > 0 ? Money::cents($afterDeduction)->percentage($rules->mkbWinstvrijstellingBp)->cents : 0;
        return [
            'profitCents' => $profit->cents, 'urencriteriumMet' => $hoursMet, 'hoursRequired' => $rules->urencriteriumHours,
            'ondernemersaftrekCents' => $deduction, 'mkbWinstvrijstellingCents' => $mkb,
            'taxableProfitCents' => $afterDeduction - $mkb,
        ];
    }
}
