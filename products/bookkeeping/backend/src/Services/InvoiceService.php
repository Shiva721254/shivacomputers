<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Compliance\InvoiceData;
use ScBms\Compliance\InvoiceValidator;
use ScBms\Compliance\Issue;
use ScBms\Framework\Database;
use ScBms\Framework\Input;
use ScBms\Framework\ValidationException;
use ScBms\Models\Company;
use ScBms\Models\Contact;
use ScBms\Models\InvoiceRecord;
use ScBms\Posting\DocumentLine;
use ScBms\Posting\PostingService;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IContactRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Repositories\Interfaces\INumberSequenceRepository;
use ScBms\Services\Interfaces\IJournalService;

/**
 * Issues a sales invoice: checks the Dutch invoice requirements, gives it a gapless number,
 * books it and stores it, all in one transaction. Required notes ("btw verlegd") are added automatically.
 */
final class InvoiceService
{
    private const DEFAULT_PAYMENT_DAYS = 30;

    public function __construct(
        private readonly Database $db,
        private readonly ICompanyRepository $companies,
        private readonly IContactRepository $contacts,
        private readonly IInvoiceRepository $invoices,
        private readonly INumberSequenceRepository $numbers,
        private readonly IJournalService $journal,
    ) {
    }

    /**
     * @param array<string, mixed> $data
     * @return array{id: int, number: string, totalCents: int}
     */
    public function issue(int $companyId, int $userId, array $data): array
    {
        $in = new Input($data);
        $contact = $this->contactOrError($companyId, $in);
        $invoiceDate = $in->date('invoiceDate', new DateTimeImmutable('today'));
        $supplyDate = $in->date('supplyDate', $invoiceDate);
        $lines = (new DocumentLineReader())->read($in, true);
        $notes = $this->notesWithRequiredTexts($in->text('notes', false, 500), $lines);
        $in->throwIfInvalid();
        $company = $this->companies->findById($companyId);
        $draft = $this->invoiceData($company, $contact, $invoiceDate, $supplyDate, $lines, $notes);
        return $this->db->transaction(fn () => $this->book($companyId, $userId, $draft, $contact));
    }

    /** @return array{id: int, number: string, totalCents: int} */
    private function book(int $companyId, int $userId, InvoiceData $draft, Contact $contact): array
    {
        $number = sprintf('%s-%04d', $draft->invoiceDate->format('Y'), $this->numbers->next($companyId, 'invoice', (int) $draft->invoiceDate->format('Y')));
        $final = $this->withNumber($draft, $number);
        $this->assertCompliant($final);
        $entry = (new PostingService())->salesInvoice($companyId, $final->invoiceDate, $number, $final->lines);
        $entryNumber = $this->journal->post($entry, $userId);
        $total = $entry->totalDebit();
        $due = $final->invoiceDate->modify('+' . self::DEFAULT_PAYMENT_DAYS . ' days');
        $id = $this->invoices->save(new InvoiceRecord(
            $companyId, (int) $contact->id, $number, $final->invoiceDate, $final->supplyDate, $due, $final->notes, $final->lines, $total, $entryNumber,
        ));
        return ['id' => $id, 'number' => $number, 'totalCents' => $total->cents];
    }

    private function contactOrError(int $companyId, Input $in): Contact
    {
        $contact = $this->contacts->find($companyId, $in->integer('contactId'));
        if ($contact === null) {
            $in->addError('contactId', 'not_found');
            return new Contact(0, $companyId, 'customer', '', '', '', '', 'NL');
        }
        return $contact;
    }

    /** @param list<DocumentLine> $lines */
    private function notesWithRequiredTexts(string $notes, array $lines): string
    {
        foreach ($lines as $line) {
            $required = $line->vatCode->requiredInvoiceNote();
            if ($required !== null && stripos($notes, $required) === false) {
                $notes = trim(ucfirst($required) . '. ' . $notes);
            }
        }
        return $notes;
    }

    /** @param list<DocumentLine> $lines */
    private function invoiceData(Company $co, Contact $c, DateTimeImmutable $date, DateTimeImmutable $supply, array $lines, string $notes): InvoiceData
    {
        return new InvoiceData(
            'pending', $date, $supply, $co->name, $co->address, $co->vatNumber, $co->kvkNumber,
            $c->name, $c->address, $c->vatNumber, $lines, $notes,
        );
    }

    private function withNumber(InvoiceData $d, string $number): InvoiceData
    {
        return new InvoiceData(
            $number, $d->invoiceDate, $d->supplyDate, $d->sellerName, $d->sellerAddress, $d->sellerVatNumber, $d->sellerKvk,
            $d->customerName, $d->customerAddress, $d->customerVatNumber, $d->lines, $d->notes,
        );
    }

    private function assertCompliant(InvoiceData $invoice): void
    {
        $issues = (new InvoiceValidator())->validate($invoice);
        if ($issues !== []) {
            $codes = array_map(fn (Issue $i) => $i->message, $issues);
            throw new ValidationException(array_combine(array_map(fn (Issue $i) => $i->code, $issues), $codes));
        }
    }
}
