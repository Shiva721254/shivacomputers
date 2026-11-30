<?php

declare(strict_types=1);

namespace ScBms\Domain;

use DateTimeImmutable;
use InvalidArgumentException;

/**
 * A balanced double-entry booking for one company. Immutable: corrections are new entries.
 */
final readonly class JournalEntry
{
    /** @param list<JournalLine> $lines */
    public function __construct(
        public string $companyId,
        public DateTimeImmutable $date,
        public string $description,
        public array $lines,
        public ?string $reference = null,
    ) {
        if ($companyId === '') {
            throw new InvalidArgumentException('An entry belongs to a company.');
        }
        if (count($lines) < 2) {
            throw new InvalidArgumentException('An entry needs at least two lines.');
        }
        if (!$this->totalDebit()->equals($this->totalCredit())) {
            throw new InvalidArgumentException(sprintf(
                'Entry is not balanced: debit %s, credit %s.',
                $this->totalDebit()->format(),
                $this->totalCredit()->format(),
            ));
        }
    }

    public function totalDebit(): Money
    {
        return array_reduce($this->lines, fn (Money $sum, JournalLine $l) => $sum->add($l->debit), Money::zero());
    }

    public function totalCredit(): Money
    {
        return array_reduce($this->lines, fn (Money $sum, JournalLine $l) => $sum->add($l->credit), Money::zero());
    }

    /** The reversal of this entry, used to correct a mistake without deleting anything. */
    public function reversal(DateTimeImmutable $date, string $reason): self
    {
        $lines = array_map(
            fn (JournalLine $l) => new JournalLine($l->accountCode, $l->credit, $l->debit, $l->vatCode, $l->vatBase?->negate()),
            $this->lines,
        );
        return new self($this->companyId, $date, "Correctie: {$reason}", $lines, $this->reference);
    }
}
