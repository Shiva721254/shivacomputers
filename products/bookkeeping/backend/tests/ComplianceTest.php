<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use PHPUnit\Framework\TestCase;
use ScBms\Compliance\InvoiceData;
use ScBms\Compliance\InvoiceValidator;
use ScBms\Compliance\KorMonitor;
use ScBms\Compliance\SuppletieAdvisor;
use ScBms\Compliance\UrencriteriumTracker;
use ScBms\Domain\Money;
use ScBms\Posting\DocumentLine;
use ScBms\Rules\TaxYearRules;
use ScBms\Vat\VatCode;

final class ComplianceTest extends TestCase
{
    private function invoice(VatCode $code, string $customerVat = '', string $notes = '', string $sellerVat = 'NL002498444B35'): InvoiceData
    {
        return new InvoiceData(
            '2027-001', new DateTimeImmutable('2027-01-10'), new DateTimeImmutable('2027-01-08'),
            'Shiva Computers', 'Fagotstraat 74, 1312 LC Almere', $sellerVat, '74760378',
            'Klant BV', 'Straat 1, Amsterdam', $customerVat,
            [new DocumentLine('PC repair', Money::fromString('100'), $code, '8000')], $notes,
        );
    }

    public function testCompleteInvoicePasses(): void
    {
        self::assertSame([], (new InvoiceValidator())->validate($this->invoice(VatCode::SalesHigh)));
    }

    public function testReverseChargeNeedsCustomerVatNumberAndNote(): void
    {
        $codes = array_map(fn ($i) => $i->code, (new InvoiceValidator())->validate($this->invoice(VatCode::SalesEuServices)));
        self::assertContains('missing_customer_vat_number', $codes);
        self::assertContains('missing_reverse_charge_note', $codes);
        self::assertSame([], (new InvoiceValidator())->validate($this->invoice(VatCode::SalesEuServices, 'DE123456789', 'Btw verlegd')));
    }

    public function testInvalidSellerVatNumber(): void
    {
        $codes = array_map(fn ($i) => $i->code, (new InvoiceValidator())->validate($this->invoice(VatCode::SalesHigh, sellerVat: 'NL123')));
        self::assertContains('invalid_seller_vat_number', $codes);
    }

    public function testSuppletieRoutes(): void
    {
        $rules = TaxYearRules::forYear(2026);
        $adv = new SuppletieAdvisor();
        $small = $adv->advise(Money::fromString('1000'), Money::fromString('1900'), new DateTimeImmutable('2027-03-01'), $rules);
        self::assertTrue($small->includeInNextReturn);
        self::assertFalse($small->fileSuppletie);
        $big = $adv->advise(Money::fromString('1000'), Money::fromString('2500'), new DateTimeImmutable('2027-03-01'), $rules);
        self::assertTrue($big->fileSuppletie);
        self::assertSame('2027-04-26', $big->deadline?->format('Y-m-d'));
    }

    public function testKorMonitor(): void
    {
        $rules = TaxYearRules::forYear(2026);
        $m = new KorMonitor();
        self::assertSame(KorMonitor::OK, $m->status(Money::fromString('10000'), $rules));
        self::assertSame(KorMonitor::WARNING, $m->status(Money::fromString('16000'), $rules));
        self::assertSame(KorMonitor::EXCEEDED, $m->status(Money::fromString('20000.01'), $rules));
    }

    public function testRulesPerYear(): void
    {
        self::assertSame(120000, TaxYearRules::forYear(2026)->zelfstandigenaftrek->cents);
        self::assertSame(90000, TaxYearRules::forYear(2027)->zelfstandigenaftrek->cents);
    }

    public function testUrencriterium(): void
    {
        $p = (new UrencriteriumTracker())->progress(700.0, new DateTimeImmutable('2027-06-30'), TaxYearRules::forYear(2027));
        self::assertSame(57, $p['percent']);
        self::assertTrue($p['onTrack']);
    }
}
