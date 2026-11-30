<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Framework\Database;
use ScBms\Framework\Input;
use ScBms\Posting\PostingService;
use ScBms\Repositories\Interfaces\IPurchaseRepository;
use ScBms\Services\Interfaces\IJournalService;

/** Books a receipt or supplier invoice, including reverse-charge and EU purchases. */
final class PurchaseService
{
    public function __construct(
        private readonly Database $db,
        private readonly IPurchaseRepository $purchases,
        private readonly IJournalService $journal,
    ) {
    }

    /**
     * @param array<string, mixed> $data
     * @return array{id: int, entryNumber: int, totalCents: int}
     */
    public function book(int $companyId, int $userId, array $data): array
    {
        $in = new Input($data);
        $reference = $in->text('reference', maxLength: 60);
        $date = $in->date('date', new DateTimeImmutable('today'));
        $paidFromBank = (bool) ($data['paidFromBank'] ?? false);
        $lines = (new DocumentLineReader())->read($in, false);
        $in->throwIfInvalid();
        $entry = (new PostingService())->purchase($companyId, $date, $reference, $lines, $paidFromBank);
        return $this->db->transaction(function () use ($companyId, $userId, $entry, $reference, $date, $paidFromBank): array {
            $entryNumber = $this->journal->post($entry, $userId);
            $total = $entry->lines[array_key_last($entry->lines)]->credit;
            $id = $this->purchases->save($companyId, $reference, $date, $total, $paidFromBank, $entryNumber);
            return ['id' => $id, 'entryNumber' => $entryNumber, 'totalCents' => $total->cents];
        });
    }
}
