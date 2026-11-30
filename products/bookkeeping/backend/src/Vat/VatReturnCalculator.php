<?php

declare(strict_types=1);

namespace ScBms\Vat;

use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\Money;
use ScBms\Domain\Period;
use ScBms\Posting\Ledger;

/**
 * Builds the btw-aangifte from the ledger, so the return always reconciles with the books.
 */
final class VatReturnCalculator
{
    public function calculate(Ledger $ledger, Period $period): VatReturn
    {
        $base = [];
        $vat = [];
        $owed = Money::zero();
        $reclaimable = Money::zero();

        foreach ($ledger->entriesIn($period) as $entry) {
            foreach ($entry->lines as $line) {
                $code = $line->vatCode;
                if ($code === null) {
                    continue;
                }
                $rubriek = $code->rubriek()?->value;
                $signed = $code->isSale()
                    ? $line->credit->subtract($line->debit)
                    : $line->debit->subtract($line->credit);

                if ($line->accountCode === C::VAT_RECLAIMABLE) {
                    $reclaimable = $reclaimable->add($line->debit->subtract($line->credit));
                    continue;
                }
                if ($line->accountCode === C::VAT_PAYABLE || $line->accountCode === C::VAT_SELF_ASSESSED) {
                    $amount = $line->credit->subtract($line->debit);
                    if ($rubriek !== null) {
                        $vat[$rubriek] = ($vat[$rubriek] ?? Money::zero())->add($amount);
                    }
                    $owed = $owed->add($amount);
                    continue;
                }
                if ($rubriek !== null && $line->vatBase !== null) {
                    $base[$rubriek] = ($base[$rubriek] ?? Money::zero())->add($signed);
                }
            }
        }
        ksort($base);
        ksort($vat);
        return new VatReturn($period, $base, $vat, $owed, $reclaimable);
    }
}
