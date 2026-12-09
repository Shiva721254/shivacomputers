<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use DomainException;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Domain\OpeningBalance;
use ScBms\Framework\Database;
use ScBms\Framework\Input;
use ScBms\Models\Company;
use ScBms\Models\InvoiceRecord;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IContactRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Services\Interfaces\IJournalService;

/**
 * Unpaid invoices from before the bookkeeping start. Each one is booked into the opening balance
 * (receivables up, owner equity up) and stored as an open invoice, so its payment is matched later.
 * Its VAT was declared in the old year, so it has no lines and touches no VAT account.
 */
final class OpeningInvoiceService
{
    private const MAX_NUMBER_LENGTH = 20;

    public function __construct(
        private readonly Database $db,
        private readonly ICompanyRepository $companies,
        private readonly IContactRepository $contacts,
        private readonly IInvoiceRepository $invoices,
        private readonly IJournalService $journal,
    ) {
    }

    /** @return list<array<string, mixed>> */
    public function list(int $companyId): array
    {
        return $this->invoices->openingInvoices($companyId);
    }

    /**
     * @param array<string, mixed> $data contactId, number, invoiceDate, dueDate, amount (incl. VAT)
     * @return array{id: int, number: string, totalCents: int}
     */
    public function add(int $companyId, ?int $userId, array $data): array
    {
        $company = $this->companies->findById($companyId) ?? throw new DomainException('Company not found.');
        $record = $this->read($company, new Input($data));
        return $this->db->transaction(function () use ($company, $record, $userId): array {
            $entryNumber = $this->journal->post($this->entry($company, $record), $userId);
            $id = $this->invoices->save($this->withEntry($record, $entryNumber));
            return ['id' => $id, 'number' => $record->number, 'totalCents' => $record->total->cents];
        });
    }

    private function read(Company $company, Input $in): InvoiceRecord
    {
        $contactId = $in->integer('contactId');
        $number = $in->text('number', true, self::MAX_NUMBER_LENGTH);
        $invoiceDate = $in->date('invoiceDate');
        $dueDate = $in->date('dueDate', $invoiceDate->modify('+14 days'));
        $amount = $in->money('amount');
        $this->validate($company, $in, $contactId, $number, $invoiceDate, $amount);
        $in->throwIfInvalid();
        return new InvoiceRecord((int) $company->id, $contactId, $number, $invoiceDate, $invoiceDate, $dueDate, 'Openstaand bij start boekhouding', [], $amount, 0, true);
    }

    private function validate(Company $company, Input $in, int $contactId, string $number, DateTimeImmutable $invoiceDate, Money $amount): void
    {
        if ($this->contacts->find((int) $company->id, $contactId) === null) {
            $in->addError('contactId', 'not_found');
        }
        if ($number !== '' && $this->invoices->numberExists((int) $company->id, $number)) {
            $in->addError('number', 'already_exists');
        }
        if ($invoiceDate >= $company->bookkeepingStart) {
            $in->addError('invoiceDate', 'not_before_start');
        }
        if ($amount->isNegative() || $amount->isZero()) {
            $in->addError('amount', 'must_be_positive');
        }
    }

    private function entry(Company $company, InvoiceRecord $record): JournalEntry
    {
        return new JournalEntry((int) $company->id, $company->bookkeepingStart, "Openstaande factuur {$record->number} (openingsbalans)", [
            JournalLine::debit(C::RECEIVABLES, $record->total),
            JournalLine::credit(C::EQUITY, $record->total),
        ], OpeningBalance::REFERENCE);
    }

    private function withEntry(InvoiceRecord $r, int $entryNumber): InvoiceRecord
    {
        return new InvoiceRecord($r->companyId, $r->contactId, $r->number, $r->invoiceDate, $r->supplyDate, $r->dueDate, $r->notes, [], $r->total, $entryNumber, true);
    }
}
