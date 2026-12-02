<?php

declare(strict_types=1);

namespace ScBms\Services;

use DomainException;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\Period;
use ScBms\Framework\Database;
use ScBms\Repositories\Interfaces\IAccountRepository;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\IJournalRepository;
use ScBms\Repositories\Interfaces\INumberSequenceRepository;
use ScBms\Repositories\Interfaces\IPeriodLockRepository;
use ScBms\Services\Interfaces\IJournalService;

/**
 * The only way a booking reaches the books: accounts must exist, the period must be open,
 * numbering is gapless and every booking is audited, all in one transaction.
 */
final class JournalService implements IJournalService
{
    private const SEQUENCE_KIND = 'journal';

    public function __construct(
        private readonly Database $db,
        private readonly IJournalRepository $journal,
        private readonly IAccountRepository $accounts,
        private readonly INumberSequenceRepository $numbers,
        private readonly IPeriodLockRepository $locks,
        private readonly IAuditLogRepository $audit,
    ) {
    }

    public function post(JournalEntry $entry, ?int $userId = null): int
    {
        $this->assertAccountsExist($entry);
        return $this->db->transaction(function () use ($entry, $userId): int {
            $this->assertPeriodOpen($entry);
            // One continuous series over all years: entry numbers are unique per company.
            $number = $this->numbers->next($entry->companyId, self::SEQUENCE_KIND, 0);
            $id = $this->journal->save($entry, $number);
            $this->audit->record($entry->companyId, $userId, 'journal.posted', 'journal_entry', (string) $id, [
                'number' => $number, 'description' => $entry->description, 'total_cents' => $entry->totalDebit()->cents,
            ]);
            return $number;
        });
    }

    public function lockPeriod(int $companyId, Period $period, ?int $userId = null): void
    {
        $this->db->transaction(function () use ($companyId, $period, $userId): void {
            $this->locks->lock($companyId, $period);
            $this->audit->record($companyId, $userId, 'period.locked', 'period', $period->label());
        });
    }

    private function assertAccountsExist(JournalEntry $entry): void
    {
        foreach ($entry->lines as $line) {
            if (!$this->accounts->exists($entry->companyId, $line->accountCode)) {
                throw new DomainException("Unknown account {$line->accountCode} for this company.");
            }
        }
    }

    private function assertPeriodOpen(JournalEntry $entry): void
    {
        if ($this->locks->isLocked($entry->companyId, $entry->date)) {
            throw new DomainException('The period of ' . $entry->date->format('Y-m-d') . ' is locked; book a correction in an open period.');
        }
    }
}
