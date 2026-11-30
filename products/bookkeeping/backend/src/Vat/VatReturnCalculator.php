<?php

declare(strict_types=1);

namespace ScBms\Vat;

use ScBms\Domain\JournalEntry;
use ScBms\Domain\Period;

/**
 * Builds the btw-aangifte from the booked entries of a period, so it always reconciles with the books.
 */
final class VatReturnCalculator
{
    /** @param list<JournalEntry> $entries */
    public function calculate(array $entries, Period $period): VatReturn
    {
        $builder = new VatReturnBuilder($period);
        foreach ($entries as $entry) {
            if (!$period->contains($entry->date)) {
                continue;
            }
            foreach ($entry->lines as $line) {
                $builder->addLine($line);
            }
        }
        return $builder->build();
    }
}
