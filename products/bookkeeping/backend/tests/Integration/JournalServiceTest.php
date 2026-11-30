<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

use DateTimeImmutable;
use DomainException;
use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Domain\FilingFrequency;
use ScBms\Domain\JournalEntry;
use ScBms\Domain\JournalLine;
use ScBms\Domain\Money;
use ScBms\Posting\DocumentLine;
use ScBms\Posting\PostingService;
use ScBms\Repositories\Pdo\PdoJournalRepository;
use ScBms\Vat\VatCode;
use ScBms\Vat\VatReturnCalculator;

final class JournalServiceTest extends DatabaseTestCase
{
    public function testNumbersAreGaplessPerCompany(): void
    {
        $a = $this->registerCompany('Shiva Computers');
        $b = $this->registerCompany('Other ZZP');
        $service = $this->journalService();
        self::assertSame(1, $service->post($this->payment($a, '2027-01-05')));
        self::assertSame(2, $service->post($this->payment($a, '2027-01-06')));
        self::assertSame(1, $service->post($this->payment($b, '2027-01-06')));
    }

    public function testUnknownAccountIsRefused(): void
    {
        $company = $this->registerCompany('Shiva Computers');
        $this->expectException(DomainException::class);
        $this->journalService()->post(new JournalEntry($company, new DateTimeImmutable('2027-01-05'), 'x', [
            JournalLine::debit('9999', Money::cents(1)),
            JournalLine::credit(C::BANK, Money::cents(1)),
        ]));
    }

    public function testLockedPeriodIsRefusedAndNothingIsSaved(): void
    {
        $company = $this->registerCompany('Shiva Computers');
        $service = $this->journalService();
        $service->lockPeriod($company, FilingFrequency::Quarterly->periodContaining(new DateTimeImmutable('2027-02-01')));
        try {
            $service->post($this->payment($company, '2027-02-10'));
            self::fail('A locked period accepted a booking.');
        } catch (DomainException) {
        }
        self::assertSame(1, $service->post($this->payment($company, '2027-04-01')));
    }

    public function testCompaniesNeverSeeEachOthersBookings(): void
    {
        $a = $this->registerCompany('Shiva Computers');
        $b = $this->registerCompany('Other ZZP');
        $this->journalService()->post($this->payment($a, '2027-01-05'));
        self::assertSame(12100, (new PdoJournalRepository($this->db))->balance($a, C::BANK)->cents);
        self::assertSame(0, (new PdoJournalRepository($this->db))->balance($b, C::BANK)->cents);
    }

    public function testReturnFromDatabaseReconcilesWithVatAccount(): void
    {
        $company = $this->registerCompany('Shiva Computers');
        $this->journalService()->post((new PostingService())->salesInvoice($company, new DateTimeImmutable('2027-03-10'), '2027-001', [
            new DocumentLine('Website', Money::fromString('333.33'), VatCode::SalesHigh, C::REVENUE_DEFAULT),
        ]));
        $repository = new PdoJournalRepository($this->db);
        $year = FilingFrequency::Yearly->periodContaining(new DateTimeImmutable('2027-03-10'));
        $return = (new VatReturnCalculator())->calculate($repository->findInPeriod($company, $year), $year);
        self::assertSame(7000, $return->owed->cents);
        self::assertSame(-$return->owed->cents, $repository->balance($company, C::VAT_PAYABLE)->cents);
    }

    public function testEveryBookingIsAudited(): void
    {
        $company = $this->registerCompany('Shiva Computers');
        $this->journalService()->post($this->payment($company, '2027-01-05'));
        $actions = $this->db->pdo()->query('SELECT action FROM audit_log ORDER BY id')->fetchAll(\PDO::FETCH_COLUMN);
        self::assertSame(['company.registered', 'journal.posted'], $actions);
    }

    private function payment(int $company, string $date): JournalEntry
    {
        return (new PostingService())->customerPayment($company, new DateTimeImmutable($date), '2027-001', Money::cents(12100));
    }
}
