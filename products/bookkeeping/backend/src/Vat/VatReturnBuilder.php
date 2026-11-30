<?php

declare(strict_types=1);

namespace ScBms\Vat;

use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Domain\Period;

/**
 * Collects journal lines of one period into the totals of a btw-aangifte.
 */
final class VatReturnBuilder
{
    /** @var array<string, Money> */
    private array $base = [];

    /** @var array<string, Money> */
    private array $vat = [];

    private Money $owed;
    private Money $reclaimable;

    public function __construct(private readonly Period $period)
    {
        $this->owed = Money::zero();
        $this->reclaimable = Money::zero();
    }

    public function addLine(JournalLine $line): void
    {
        if ($line->vatCode === null) {
            return;
        }
        match ($line->accountCode) {
            C::VAT_RECLAIMABLE => $this->addReclaimable($line),
            C::VAT_PAYABLE, C::VAT_SELF_ASSESSED => $this->addOwed($line),
            default => $this->addBase($line),
        };
    }

    public function build(): VatReturn
    {
        ksort($this->base);
        ksort($this->vat);
        return new VatReturn($this->period, $this->base, $this->vat, $this->owed, $this->reclaimable);
    }

    private function addReclaimable(JournalLine $line): void
    {
        $this->reclaimable = $this->reclaimable->add($line->debit->subtract($line->credit));
    }

    private function addOwed(JournalLine $line): void
    {
        $amount = $line->credit->subtract($line->debit);
        $this->owed = $this->owed->add($amount);
        $rubriek = $line->vatCode?->rubriek()?->value;
        if ($rubriek !== null) {
            $this->vat[$rubriek] = ($this->vat[$rubriek] ?? Money::zero())->add($amount);
        }
    }

    private function addBase(JournalLine $line): void
    {
        $rubriek = $line->vatCode?->rubriek()?->value;
        if ($rubriek === null || $line->vatBase === null) {
            return;
        }
        $signed = $line->vatCode->isSale()
            ? $line->credit->subtract($line->debit)
            : $line->debit->subtract($line->credit);
        $this->base[$rubriek] = ($this->base[$rubriek] ?? Money::zero())->add($signed);
    }
}
