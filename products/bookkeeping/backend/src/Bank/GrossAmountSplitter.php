<?php

declare(strict_types=1);

namespace ScBms\Bank;

use ScBms\Domain\Money;
use ScBms\Vat\VatCode;

/**
 * A bank payment is the gross amount; bookkeeping needs the net amount per btw code.
 * The net is chosen so that net + btw (rounded the normal way) is exactly the gross.
 */
final class GrossAmountSplitter
{
    public function net(Money $gross, VatCode $code): Money
    {
        if (!$code->vatOnInvoice() || $code->rateBasisPoints() === 0) {
            return $gross;
        }
        $rate = $code->rateBasisPoints();
        $net = Money::cents((int) round($gross->cents * 10000 / (10000 + $rate)));
        $difference = $gross->cents - $net->cents - $net->percentage($rate)->cents;
        return Money::cents($net->cents + $difference);
    }
}
