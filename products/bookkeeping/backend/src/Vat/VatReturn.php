<?php

declare(strict_types=1);

namespace ScBms\Vat;

use ScBms\Domain\Money;
use ScBms\Domain\Period;

/**
 * A prepared btw-aangifte: exact amounts per rubriek plus the whole-euro figures to enter.
 */
final readonly class VatReturn
{
    /**
     * @param array<string, Money> $base per rubriek value
     * @param array<string, Money> $vat  per rubriek value (only rubrieken where VAT is owed)
     */
    public function __construct(
        public Period $period,
        public array $base,
        public array $vat,
        public Money $owed,
        public Money $reclaimable,
    ) {
    }

    /** 5c: owed minus voorbelasting. Positive = to pay, negative = refund. */
    public function balance(): Money
    {
        return $this->owed->subtract($this->reclaimable);
    }

    /**
     * Whole euros for the form: amounts owed rounded down, voorbelasting rounded up
     * (rounding in the filer's favour, as the Belastingdienst allows).
     *
     * @return array<string, int>
     */
    public function formFigures(): array
    {
        $out = [];
        foreach ($this->base as $r => $m) {
            $out["{$r}_omzet"] = $m->wholeEurosDown();
        }
        foreach ($this->vat as $r => $m) {
            $out["{$r}_btw"] = $m->wholeEurosDown();
        }
        $owed = array_sum(array_map(fn (Money $m) => $m->wholeEurosDown(), $this->vat));
        $reclaim = intdiv($this->reclaimable->cents + 99, 100);
        $out['5a'] = $owed;
        $out['5b'] = $reclaim;
        $out['5c'] = $owed - $reclaim;
        $out['5g'] = $owed - $reclaim;
        return $out;
    }
}
