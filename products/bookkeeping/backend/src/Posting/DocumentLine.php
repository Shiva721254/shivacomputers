<?php

declare(strict_types=1);

namespace ScBms\Posting;

use ScBms\Domain\Money;
use ScBms\Vat\VatCode;

/** One line of an invoice or receipt: net amount, btw code and the revenue/cost account. */
final readonly class DocumentLine
{
    public function __construct(
        public string $description,
        public Money $net,
        public VatCode $vatCode,
        public string $accountCode,
    ) {
    }

    public function vat(): Money
    {
        return $this->net->percentage($this->vatCode->rateBasisPoints());
    }
}
