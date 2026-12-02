<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use PHPUnit\Framework\TestCase;
use ScBms\Domain\FilingFrequency;
use ScBms\Mail\InvoiceEmailRenderer;
use ScBms\Models\Company;

final class InvoiceEmailRendererTest extends TestCase
{
    public function testShowsRequiredFieldsAndPaymentInstruction(): void
    {
        $seller = new Company(1, 'Shiva Computers', 'Fagotstraat 74, 1312 LC Almere', '74760378', 'NL002498444B35', FilingFrequency::Yearly, new DateTimeImmutable('2027-01-01'), 'NL91ABNA0417164300', 'a@b.nl');
        $html = (new InvoiceEmailRenderer())->render($seller, $this->invoice(12100));
        foreach (['Factuur 2027-0001', 'KVK 74760378', 'NL002498444B35', 'Klant &lt;BV&gt;', '€ 121,00', '€ 21,00', 'NL91ABNA0417164300', '12-03-2027'] as $text) {
            self::assertStringContainsString($text, $html);
        }
    }

    public function testCreditNoteHasNoPaymentRequest(): void
    {
        $seller = new Company(1, 'S', 'A', '1', 'NL1', FilingFrequency::Yearly, new DateTimeImmutable('2027-01-01'));
        $html = (new InvoiceEmailRenderer())->render($seller, $this->invoice(-12100));
        self::assertStringContainsString('Creditnota', $html);
        self::assertStringNotContainsString('overmaken', $html);
    }

    /** @return array<string, mixed> */
    private function invoice(int $total): array
    {
        $sign = $total < 0 ? -1 : 1;
        return [
            'invoice_number' => '2027-0001', 'invoice_date' => '2027-02-10', 'supply_date' => '2027-02-10', 'due_date' => '2027-03-12',
            'customer_name' => 'Klant <BV>', 'customer_address' => 'Almere', 'customer_vat_number' => '', 'notes' => '', 'total_cents' => $total,
            'lines' => [['description' => 'PC repair', 'net_cents' => $sign * 10000, 'vat_cents' => $sign * 2100]],
        ];
    }
}
