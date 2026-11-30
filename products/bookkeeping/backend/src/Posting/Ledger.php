<?php

declare(strict_types=1);

namespace ScBms\Posting;

use DateTimeImmutable;
use DomainException;
use ScBms\Domain\ChartOfAccounts;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\Money;
use ScBms\Domain\Period;

/**
 * In-memory ledger of one company: the rules every storage implementation must keep.
 * Gapless entry numbers, no posting into locked periods, accounts must exist.
 */
final class Ledger
{
    /** @var array<int, JournalEntry> keyed by entry number */
    private array $entries = [];

    /** @var list<Period> */
    private array $locked = [];

    public function __construct(public readonly string $companyId, private readonly ChartOfAccounts $accounts)
    {
    }

    public function post(JournalEntry $entry): int
    {
        if ($entry->companyId !== $this->companyId) {
            throw new DomainException('Entry belongs to another company.');
        }
        foreach ($entry->lines as $line) {
            $this->accounts->get($line->accountCode);
        }
        if ($this->isLocked($entry->date)) {
            throw new DomainException('The period of ' . $entry->date->format('Y-m-d') . ' is locked; book a correction in an open period.');
        }
        $number = count($this->entries) + 1;
        $this->entries[$number] = $entry;
        return $number;
    }

    public function lock(Period $period): void
    {
        $this->locked[] = $period;
    }

    public function isLocked(DateTimeImmutable $date): bool
    {
        foreach ($this->locked as $p) {
            if ($p->contains($date)) {
                return true;
            }
        }
        return false;
    }

    /** @return list<JournalEntry> */
    public function entriesIn(Period $period): array
    {
        return array_values(array_filter($this->entries, fn (JournalEntry $e) => $period->contains($e->date)));
    }

    /** Debit minus credit for an account over all entries. */
    public function balance(string $accountCode): Money
    {
        $sum = Money::zero();
        foreach ($this->entries as $entry) {
            foreach ($entry->lines as $line) {
                if ($line->accountCode === $accountCode) {
                    $sum = $sum->add($line->debit)->subtract($line->credit);
                }
            }
        }
        return $sum;
    }
}
